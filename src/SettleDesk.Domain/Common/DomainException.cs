namespace SettleDesk.Domain.Common;

/// <summary>Raised when a domain rule is violated.</summary>
public sealed class DomainException(string message) : Exception(message);
