using System.Net.WebSockets;
using Capybara.Chat.Shared;

namespace Capybara.Chat.Server.Services;

public sealed class ChatWebSocketSession(
    FakeChatService fakeChatService,
    ILogger<ChatWebSocketSession> logger)
{
    public async Task RunAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var sessionId = Guid.NewGuid().ToString("n");

        await SocketJsonProtocol.SendAsync(
            socket,
            new ProtocolMessage(
                ChatProtocol.SessionReady,
                SessionId: sessionId,
                Content: "Session established.",
                Timestamp: DateTimeOffset.UtcNow),
            cancellationToken);

        try
        {
            while (socket.State == WebSocketState.Open &&
                   !cancellationToken.IsCancellationRequested)
            {
                ProtocolMessage? request;

                try
                {
                    request = await SocketJsonProtocol.ReceiveAsync(
                        socket,
                        cancellationToken);
                }
                catch (InvalidDataException ex)
                {
                    logger.LogWarning(
                        ex,
                        "Invalid protocol frame received for session {SessionId}.",
                        sessionId);

                    await SendErrorAsync(
                        socket,
                        sessionId,
                        ex.Message,
                        cancellationToken);

                    continue;
                }

                if (request is null)
                {
                    logger.LogInformation(
                        "Client closed WebSocket for session {SessionId}.",
                        sessionId);
                    break;
                }

                if (!string.Equals(
                        request.Type,
                        ChatProtocol.UserMessage,
                        StringComparison.Ordinal))
                {
                    await SendErrorAsync(
                        socket,
                        sessionId,
                        $"Unsupported frame type: {request.Type}",
                        cancellationToken,
                        request.MessageId);

                    continue;
                }

                if (string.IsNullOrWhiteSpace(request.Content))
                {
                    await SendErrorAsync(
                        socket,
                        sessionId,
                        "User message content is required.",
                        cancellationToken,
                        request.MessageId);

                    continue;
                }

                await StreamAssistantReplyAsync(
                    socket,
                    sessionId,
                    request,
                    cancellationToken);
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(
                "Session {SessionId} cancelled.",
                sessionId);
        }
        finally
        {
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                await socket.CloseAsync(
                    WebSocketCloseStatus.NormalClosure,
                    "Closing session.",
                    CancellationToken.None);
            }
        }
    }

    private async Task StreamAssistantReplyAsync(
        WebSocket socket,
        string sessionId,
        ProtocolMessage request,
        CancellationToken cancellationToken)
    {
        var assistantMessageId = Guid.NewGuid().ToString("n");
        var sequence = 0;

        await foreach (var chunk in fakeChatService.StreamReplyAsync(
                           sessionId,
                           request.Content!,
                           cancellationToken))
        {
            var delta = new ProtocolMessage(
                ChatProtocol.AssistantDelta,
                SessionId: sessionId,
                MessageId: assistantMessageId,
                ReplyTo: request.MessageId,
                Role: ChatRoles.Assistant,
                Content: chunk,
                Sequence: sequence++,
                Timestamp: DateTimeOffset.UtcNow);

            await SocketJsonProtocol.SendAsync(
                socket,
                delta,
                cancellationToken);
        }

        var completed = new ProtocolMessage(
            ChatProtocol.AssistantCompleted,
            SessionId: sessionId,
            MessageId: assistantMessageId,
            ReplyTo: request.MessageId,
            Role: ChatRoles.Assistant,
            Sequence: sequence,
            IsFinal: true,
            Timestamp: DateTimeOffset.UtcNow);

        await SocketJsonProtocol.SendAsync(
            socket,
            completed,
            cancellationToken);
    }

    private static Task SendErrorAsync(
        WebSocket socket,
        string sessionId,
        string error,
        CancellationToken cancellationToken,
        string? replyTo = null)
    {
        var frame = new ProtocolMessage(
            ChatProtocol.Error,
            SessionId: sessionId,
            ReplyTo: replyTo,
            Error: error,
            IsFinal: true,
            Timestamp: DateTimeOffset.UtcNow);

        return SocketJsonProtocol.SendAsync(
            socket,
            frame,
            cancellationToken);
    }
}
