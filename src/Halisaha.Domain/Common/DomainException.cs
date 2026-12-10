namespace Halisaha.Domain.Common;

public enum DomainErrorKind
{
    /// <summary>The request itself is invalid (400).</summary>
    Validation,
    
    /// <summary>The request is valid but conflicts with the current state (409).</summary>
    Conflict,

    /// <summary>The caller is known but not allowed to do this (403).</summary>
    Forbidden,

    /// <summary>The caller could not be identified, e.g. wrong email or password (401).</summary>
    Unauthenticated,

    /// <summary>The caller must wait before trying again, e.g. a locked account (429).</summary>
    TooManyRequests,

    /// <summary>The resource named in the URL does not exist (404). A bad reference inside the body is Validation.</summary>
    NotFound,

    /// <summary>A service the operation depends on is not available right now, e.g. the language model (503).</summary>
    Unavailable,
}

/// <summary>
/// Thrown when an operation breaks a business rule.
/// The API maps <see cref="DomainErrorKind"/> to an HTTP status code.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainErrorKind Kind { get; }
    public string Code { get; }

    public DomainException(DomainErrorKind kind, string code, string message) : base(message)
    {
        Kind = kind;
        Code = code;
    }

    public static DomainException Validation(string code, string message) => new(DomainErrorKind.Validation, code, message);
    public static DomainException Conflict(string code, string message) => new(DomainErrorKind.Conflict, code, message);
    public static DomainException Forbidden(string code, string message) => new(DomainErrorKind.Forbidden, code, message);
    public static DomainException Unauthenticated(string code, string message) => new(DomainErrorKind.Unauthenticated, code, message);
    public static DomainException TooManyRequests(string code, string message) => new(DomainErrorKind.TooManyRequests, code, message);
    public static DomainException NotFound(string code, string message) => new(DomainErrorKind.NotFound, code, message);
    public static DomainException Unavailable(string code, string message) => new(DomainErrorKind.Unavailable, code, message);
}