namespace Capybara.Chat.Shared;

public sealed record ProtocolMessage(
    string Type,
    string? SessionId = null,
    string? MessageId = null,
    string? ReplyTo = null,
    string? Role = null,
    string? Content = null,
    int? Sequence = null,
    bool? IsFinal = null,
    string? Error = null,
    DateTimeOffset? Timestamp = null);
