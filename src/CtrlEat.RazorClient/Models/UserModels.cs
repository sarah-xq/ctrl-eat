namespace CtrlEat.RazorClient.Models;

public sealed record UserProfileResponse
{
    public int? CalorieGoal { get; init; }
}

public sealed record UpdateCalorieGoalRequest
{
    public int CalorieGoal { get; init; }
}

public sealed record ProfilePictureResponse
{
    public string Format { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
}

public sealed record UserProfilePicture(byte[] Content, string ContentType);
