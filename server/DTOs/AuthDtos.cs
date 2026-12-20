using System.ComponentModel.DataAnnotations;
using ProjectG.Models;

namespace ProjectG.DTOs;

public class RegisterRequest
{
    [Required(ErrorMessage = "Нік обов'язковий")]
    [StringLength(30, MinimumLength = 3, ErrorMessage = "Нік: від 3 до 30 символів")]
    [RegularExpression(@"^[a-zA-Z0-9_]+$", ErrorMessage = "Нік: лише латиниця, цифри та _")]
    public string Username { get; set; } = string.Empty;

    [StringLength(50, ErrorMessage = "Ім'я: до 50 символів")]
    public string? DisplayName { get; set; }

    [Required(ErrorMessage = "Email обов'язковий")]
    [EmailAddress(ErrorMessage = "Некоректний email")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Пароль обов'язковий")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Пароль: від 8 до 100 символів")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).+$", ErrorMessage = "Пароль має містити літери та цифри")]
    public string Password { get; set; } = string.Empty;
}

public class LoginRequest
{
    [Required(ErrorMessage = "Email обов'язковий")]
    [EmailAddress(ErrorMessage = "Некоректний email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Пароль обов'язковий")]
    public string Password { get; set; } = string.Empty;
}

public class RefreshRequest
{
    [Required(ErrorMessage = "Refresh token обов'язковий")]
    public string RefreshToken { get; set; } = string.Empty;
}


// Повні дані власника акаунта (з email)
public record UserDto(
    string Id,
    string Username,
    string DisplayName,
    string Email,
    string? Bio,
    string? AvatarUrl
);

public record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    UserDto User
);

public static class UserMappings
{
    public static UserDto ToDto(this User u) =>
        new(u.Id, u.Username, u.DisplayName, u.Email, u.Bio, u.AvatarUrl);

    public static PublicUserDto ToPublicDto(this User u) =>
        new(u.Id, u.Username, u.DisplayName, u.AvatarUrl);
}