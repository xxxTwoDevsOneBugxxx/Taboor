namespace Taboor_Application.Common.Exceptions;

/// <summary>
/// Unified application exception for all domain and business-level failures.
/// </summary>
public class AppException : Exception
{
    public ErrorType ErrorType { get; }
    public string? ErrorCode { get; }
    public int? RetryAfterSeconds { get; }
    public IDictionary<string, string[]>? ValidationErrors { get; }

    public AppException(string message, ErrorType errorType, string? errorCode = null, int? retryAfterSeconds = null) : base(message)
    {
        ErrorType = errorType;
        ErrorCode = errorCode;
        RetryAfterSeconds = retryAfterSeconds;
    }

    public AppException(IDictionary<string, string[]> validationErrors, string? errorCode = null)
        : base("One or more validation failures have occurred.")
    {
        ErrorType = ErrorType.Validation;
        ErrorCode = errorCode;
        ValidationErrors = validationErrors;
    }

    #region Static Factory Helpers

    public static AppException NotFound(string message, string? errorCode = null)
        => new(message, ErrorType.NotFound, errorCode);

    public static AppException Conflict(string message, string? errorCode = null)
        => new(message, ErrorType.Conflict, errorCode);

    public static AppException Forbidden(string message = "You do not have permission to access this resource.", string? errorCode = null)
        => new(message, ErrorType.Forbidden, errorCode);

    public static AppException Unauthorized(string message = "Unauthorized access.", string? errorCode = null)
        => new(message, ErrorType.Unauthorized, errorCode);

    public static AppException TooManyRequests(string message, int retryAfterSeconds, string? errorCode = null)
        => new(message, ErrorType.TooManyRequests, errorCode, retryAfterSeconds);

    public static AppException ServiceUnavailable(string message, string? errorCode = null)
        => new(message, ErrorType.ServiceUnavailable, errorCode);

    public static AppException Validation(string message, string? errorCode = null)
        => new(message, ErrorType.Validation, errorCode);

    public static AppException Validation(string propertyName, string errorMessage, string? errorCode = null)
        => new(new Dictionary<string, string[]> { [propertyName] = [errorMessage] }, errorCode);

    public static AppException Validation(IDictionary<string, string[]> errors, string? errorCode = null)
        => new(errors, errorCode);

    #endregion
}
