using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using ProjectG.Data;
using ProjectG.DTOs;
using ProjectG.Models;
using ProjectG.Services;
using MongoDB.Driver;

namespace ProjectG.Controllers;

[ApiController]
[Route("api/[controller]")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AuthController(
    MongoDbContext db,
    ITokenService tokens,
    IPasswordHasher<User> hasher,
    IOptions<JwtSettings> jwt,
    IWebHostEnvironment environment) : ControllerBase
{
    private const string RefreshCookie = "projectg_refresh";
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(10);

    // фіктивный хеш
    private static readonly string DummyHash =
        new PasswordHasher<User>().HashPassword(new User(), "Dummy-password-123");

    // POST /api/auth/register
    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(RegisterRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var username = req.Username.Trim().ToLowerInvariant();

        if (await db.Users.Find(u => u.Email == email).AnyAsync())
        { return Conflict(new { message = "Користувач із таким email вже існує" }); }

        if (await db.Users.Find(u => u.Username == username).AnyAsync())
        { return Conflict(new { message = "Цей нік уже зайнятий" }); }

        var displayName = string.IsNullOrWhiteSpace(req.DisplayName) ? req.Username.Trim() : req.DisplayName.Trim();

        var user = new User { Email = email, Username = username, DisplayName = displayName };
        user.PasswordHash = hasher.HashPassword(user, req.Password);

        try
        { await db.Users.InsertOneAsync(user); }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        { return Conflict(new { message = "Користувач із таким email або ніком вже існує" }); }

        return StatusCode(StatusCodes.Status201Created, user.ToDto());
    }

    // POST /api/auth/login
    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(LoginRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Users.Find(u => u.Email == email).FirstOrDefaultAsync();

        var invalid = Unauthorized(new { message = "Невірний email або пароль" });

        if (user is null)
        {
            // щоб час відповіді не видавав що емейла не існує
            hasher.VerifyHashedPassword(new User(), DummyHash, req.Password);
            return invalid;
        }

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password);
        if (result == PasswordVerificationResult.Failed) return invalid;

        var issued = await IssueTokensAsync(user);
        WriteRefreshCookie(issued.Token, issued.Expires);
        return Ok(issued.Response);
    }

    // POST /api/auth/refresh
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        if (!IsSessionRequest()) return BadRequest();
        if (!Request.Cookies.TryGetValue(RefreshCookie, out var refresh))
            return Unauthorized(new { message = "Сесія завершилася. Увійдіть знову" });

        var hash = tokens.Hash(refresh);
        var stored = await db.RefreshTokens.Find(t => t.TokenHash == hash).FirstOrDefaultAsync();

        if (stored is null)
        { return Unauthorized(new { message = "Недійсний refresh token" }); }

        if (stored.IsRevoked && stored.ReplacedByTokenHash != null)
        {
            if (stored.RevokedAt > DateTime.UtcNow - ReuseGrace)
            { return Conflict(new { message = "Оновлення сесії вже виконується. Спробуйте ще раз" }); }

            await db.RefreshTokens.UpdateManyAsync(
                t => t.UserId == stored.UserId && t.RevokedAt == null,
                Builders<RefreshToken>.Update.Set(t => t.RevokedAt, (DateTime?)DateTime.UtcNow));

            return Unauthorized(new { message = "Refresh token уже використано. Увійдіть знову" });
        }

        if (!stored.IsActive)
        { return Unauthorized(new { message = "Refresh token недійсний або прострочений" }); }

        var user = await db.Users.Find(u => u.Id == stored.UserId).FirstOrDefaultAsync();
        if (user is null)
        { return Unauthorized(new { message = "Користувача не знайдено" }); }

        var revoked = await db.RefreshTokens.UpdateOneAsync(
            t => t.Id == stored.Id && t.RevokedAt == null,
            Builders<RefreshToken>.Update.Set(t => t.RevokedAt, (DateTime?)DateTime.UtcNow));

        if (revoked.ModifiedCount == 0)
        { return Conflict(new { message = "Оновлення сесії вже виконується. Спробуйте ще раз" }); }

        var issued = await IssueTokensAsync(user);

        await db.RefreshTokens.UpdateOneAsync(
            t => t.Id == stored.Id,
            Builders<RefreshToken>.Update.Set(t => t.ReplacedByTokenHash, issued.Hash));

        WriteRefreshCookie(issued.Token, issued.Expires);
        return Ok(issued.Response);
    }

    // POST /api/auth/logout
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (!IsSessionRequest()) return BadRequest();

        if (Request.Cookies.TryGetValue(RefreshCookie, out var refresh))
        {
            var hash = tokens.Hash(refresh);
            await db.RefreshTokens.UpdateOneAsync(
                t => t.TokenHash == hash && t.RevokedAt == null,
                Builders<RefreshToken>.Update.Set(t => t.RevokedAt, (DateTime?)DateTime.UtcNow));
        }
        Response.Cookies.Delete(RefreshCookie, RefreshCookieOptions());
        return NoContent();
    }

    // GET /api/auth/me
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var id = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (id is null) return Unauthorized();

        var user = await db.Users.Find(u => u.Id == id).FirstOrDefaultAsync();
        return user is null ? Unauthorized() : Ok(user.ToDto());
    }

    // Цей заголовок не можна виставити з cross-origin HTML-форми.
    private bool IsSessionRequest() => Request.Headers["X-ProjectG-Session"] == "1"
        && (!Request.Headers.TryGetValue("Sec-Fetch-Site", out var site) || site == "same-origin");

    private CookieOptions RefreshCookieOptions() => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = Request.IsHttps || !environment.IsDevelopment(),
        Path = "/api/auth"
    };

    private void WriteRefreshCookie(string token, DateTime expires)
    {
        var options = RefreshCookieOptions();
        options.Expires = expires;
        Response.Cookies.Append(RefreshCookie, token, options);
    }

    private async Task<(AuthResponse Response, string Token, string Hash, DateTime Expires)> IssueTokensAsync(User user)
    {
        var (access, expires) = tokens.CreateAccessToken(user);
        var refresh = tokens.CreateRefreshToken();
        var refreshHash = tokens.Hash(refresh);
        var refreshExpires = DateTime.UtcNow.AddDays(jwt.Value.RefreshTokenDays);

        await db.RefreshTokens.InsertOneAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = refreshExpires
        });

        return (new AuthResponse(access, expires, user.ToDto()), refresh, refreshHash, refreshExpires);
    }
}