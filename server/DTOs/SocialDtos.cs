using System.ComponentModel.DataAnnotations;

namespace ProjectG.DTOs;

// дані дл відображення профілю 
public record PublicUserDto(
    string Id, 
    string Username, 
    string DisplayName, 
    string? AvatarUrl
);

// FriendshipStatus
public record UserSearchResultDto(
    string Id,
    string Username,
    string DisplayName,
    string? AvatarUrl,
    string FriendshipStatus
);

public record PublicProfileDto(
    string Id, 
    string Username,
    string DisplayName,
    string? Bio, 
    string? AvatarUrl,
    string FriendshipStatus
);

public record FriendRequestDto(string RequestId, PublicUserDto User, DateTime CreatedAt);

public class UpdateProfileRequest
{
    [Required(ErrorMessage = "Ім'я обов'язкове")]
    [StringLength(50, MinimumLength = 1)]
    public string DisplayName { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Опис: до 500 символів")]
    public string? Bio { get; set; }

    [StringLength(500)]
    [Url(ErrorMessage = "Некоректне посилання на аватар")]
    public string? AvatarUrl { get; set; }
}

public class SendFriendRequest
{
    [Required(ErrorMessage = "Вкажіть нік")]
    public string Username { get; set; } = string.Empty;
}