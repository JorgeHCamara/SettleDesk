namespace SettleDesk.FailureInjector;

public sealed record PoisonRequest(int? Count);

public sealed record TimeoutRequest(bool Enabled, int? Seconds, int? Documents);

public sealed record SlowSqlRequest(bool Enabled, int? Milliseconds);

public sealed record BacklogRequest(bool Enabled, int? Documents);

public sealed record DuplicateRequest(int? Count);

public sealed record BadDeployRequest(bool Enabled);

public sealed record LabFlagsDto(int ExtractDelaySeconds, int SlowSqlMilliseconds, bool ApiFault);

public sealed record LabConsumerDto(string Queue, bool Enabled, string State);

/// <summary>What is switched on right now. <see cref="ConsumerError"/> is set when Lambda could not be asked.</summary>
public sealed record LabStateDto(
    LabFlagsDto Flags,
    IReadOnlyList<LabConsumerDto> Consumers,
    string? ConsumerError,
    bool TrafficRunning,
    long TrafficRequests,
    string? TrafficError,
    bool AnyFailureOn);

public sealed record LabActionDto(string Failure, string Detail, IReadOnlyList<Guid> DocumentIds);
