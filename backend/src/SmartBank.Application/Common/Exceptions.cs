namespace SmartBank.Application.Common;

/// <summary>Base for errors that are safe to show to API clients.</summary>
public abstract class AppException : Exception
{
    protected AppException(string message, int statusCode, string code) : base(message)
    {
        StatusCode = statusCode;
        Code = code;
    }

    public int StatusCode { get; }
    public string Code { get; }
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string message) : base(message, 404, "NOT_FOUND") { }
    public static NotFoundException For(string entity, object key) => new($"{entity} '{key}' was not found.");
}

public sealed class BusinessRuleException : AppException
{
    public BusinessRuleException(string message, string code = "BUSINESS_RULE") : base(message, 400, code) { }
}

public sealed class ConflictException : AppException
{
    public ConflictException(string message) : base(message, 409, "CONFLICT") { }
}

public sealed class ForbiddenException : AppException
{
    public ForbiddenException(string message = "You do not have access to this resource.") : base(message, 403, "FORBIDDEN") { }
}

public sealed class UnauthorizedAppException : AppException
{
    public UnauthorizedAppException(string message) : base(message, 401, "UNAUTHORIZED") { }
}
