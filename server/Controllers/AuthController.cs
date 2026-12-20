using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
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
public class AuthController(
    MongoDbContext db,
    ITokenService tokens,
    IPasswordHasher<User> hasher,
    IOptions<JwtSettings> jwt) : ControllerBase
{
    // POST /api/auth/register
    [HttpPost("register")]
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
    public async Task<IActionResult> Login(LoginRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Users.Find(u => u.Email == email).FirstOrDefaultAsync();

        var invalid = Unauthorized(new { message = "Невірний email або пароль" });
        if (user is null) return invalid;

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password);
        if (result == PasswordVerificationResult.Failed) return invalid;

        var (response, _) = await IssueTokensAsync(user);
        return Ok(response);
    }

    // POST /api/auth/refresh
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshRequest req)
    {
        var hash = tokens.Hash(req.RefreshToken);
        var stored = await db.RefreshTokens.Find(t => t.TokenHash == hash).FirstOrDefaultAsync();

        if (stored is null)
        { return Unauthorized(new { message = "Недійсний refresh token" }); }

        if (stored.IsRevoked && stored.ReplacedByTokenHash != null)
        {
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
        { return Unauthorized(new { message = "Refresh token уже використано" }); }

        var (response, newHash) = await IssueTokensAsync(user);

        await db.RefreshTokens.UpdateOneAsync(
            t => t.Id == stored.Id,
            Builders<RefreshToken>.Update.Set(t => t.ReplacedByTokenHash, newHash));

        return Ok(response);
    }

    // POST /api/auth/logout
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest req)
    {
        var hash = tokens.Hash(req.RefreshToken);

        await db.RefreshTokens.UpdateOneAsync(
            t => t.TokenHash == hash && t.RevokedAt == null,
            Builders<RefreshToken>.Update.Set(t => t.RevokedAt, (DateTime?)DateTime.UtcNow));

        return NoContent(); 
    }

    // GET /api/auth/me
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var id = User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value;
        var user = await db.Users.Find(u => u.Id == id).FirstOrDefaultAsync();
        return user is null ? Unauthorized() : Ok(user.ToDto());
    }

    private async Task<(AuthResponse Response, string RefreshHash)> IssueTokensAsync(User user)
    {
        var (access, expires) = tokens.CreateAccessToken(user);
        var refresh = tokens.CreateRefreshToken();
        var refreshHash = tokens.Hash(refresh);

        await db.RefreshTokens.InsertOneAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = DateTime.UtcNow.AddDays(jwt.Value.RefreshTokenDays)
        });

        return (new AuthResponse(access, expires, refresh, user.ToDto()), refreshHash);
    }
}