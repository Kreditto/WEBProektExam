using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using ProjectG.Data;
using ProjectG.DTOs;
using ProjectG.Models;
using ProjectG.Services;

namespace ProjectG.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(
    AppDbContext db,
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

        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(new { message = "Користувач із таким email вже існує" });

        if (await db.Users.AnyAsync(u => u.Username == username))
            return Conflict(new { message = "Цей нік уже зайнятий" });

        var displayName = string.IsNullOrWhiteSpace(req.DisplayName)
            ? req.Username.Trim()
            : req.DisplayName.Trim();

        var user = new User { Email = email, Username = username, DisplayName = displayName };
        user.PasswordHash = hasher.HashPassword(user, req.Password); 

        db.Users.Add(user);
        await db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, user.ToDto());
    }

    // POST /api/auth/login
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);

        var invalid = Unauthorized(new { message = "Невірний email або пароль" });

        if (user is null) return invalid;

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password);
        if (result == PasswordVerificationResult.Failed) return invalid;

        var response = IssueTokens(user, out _);
        await db.SaveChangesAsync();
        return Ok(response);
    }

    // POST /api/auth/refresh
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshRequest req)
    {
        var hash = tokens.Hash(req.RefreshToken);

        var stored = await db.RefreshTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash);

        if (stored is null)
            return Unauthorized(new { message = "Недійсний refresh token" });

        if (stored.IsRevoked && stored.ReplacedByTokenHash != null)
        {
            var now = DateTime.UtcNow;
            await db.RefreshTokens
                .Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));

            return Unauthorized(new { message = "Refresh token уже використано. Увійдіть знову" });
        }

        if (!stored.IsActive)
            return Unauthorized(new { message = "Refresh token недійсний або прострочений" });

        var response = IssueTokens(stored.User, out var newHash);
        stored.RevokedAt = DateTime.UtcNow;
        stored.ReplacedByTokenHash = newHash;

        await db.SaveChangesAsync();
        return Ok(response);
    }

    // POST /api/auth/logout
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest req)
    {
        var hash = tokens.Hash(req.RefreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);

        if (stored is { IsActive: true })
        {
            stored.RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        return NoContent(); 
    }

    // GET /api/auth/me
    // поточний користувач
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var id = int.Parse(User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value);
        var user = await db.Users.FindAsync(id);
        return user is null ? Unauthorized() : Ok(user.ToDto());
    }

    private AuthResponse IssueTokens(User user, out string refreshHash)
    {
        var (access, expires) = tokens.CreateAccessToken(user);
        var refresh = tokens.CreateRefreshToken();
        refreshHash = tokens.Hash(refresh);

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = DateTime.UtcNow.AddDays(jwt.Value.RefreshTokenDays)
        });

        return new AuthResponse(access, expires, refresh, user.ToDto());
    }
}