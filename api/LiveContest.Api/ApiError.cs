namespace LiveContest.Api;

public record ApiError(string Error, string Message, object? Details = null);
