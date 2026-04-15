namespace Capybara.Chat.Shared;

public static class ChatProtocol
{
    public const string SessionReady = "session.ready";
    public const string UserMessage = "chat.user";
    public const string AssistantDelta = "chat.assistant.delta";
    public const string AssistantCompleted = "chat.assistant.completed";
    public const string Error = "error";
}

public static class ChatRoles
{
    public const string User = "user";
    public const string Assistant = "assistant";
    public const string System = "system";
}
