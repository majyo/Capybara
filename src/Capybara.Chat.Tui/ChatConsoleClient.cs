using System.Net.WebSockets;
using System.Text;
using Capybara.Chat.Shared;

namespace Capybara.Chat.Tui;

public sealed class ChatConsoleClient(Uri endpoint)
{
    private readonly Uri _endpoint = endpoint;
    private string? _sessionId;

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        Console.OutputEncoding = Encoding.UTF8;

        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(_endpoint, cancellationToken);

        var ready = await SocketJsonProtocol.ReceiveAsync(
            socket,
            cancellationToken)
            ?? throw new InvalidOperationException(
                "Server closed the connection before initialization.");

        if (!string.Equals(
                ready.Type,
                ChatProtocol.SessionReady,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Expected {ChatProtocol.SessionReady} but received {ready.Type}.");
        }

        _sessionId = ready.SessionId
            ?? throw new InvalidOperationException("Missing session id.");

        RenderBanner();

        while (socket.State == WebSocketState.Open &&
               !cancellationToken.IsCancellationRequested)
        {
            WritePrompt("you", ConsoleColor.Cyan);
            var input = Console.ReadLine();

            if (input is null ||
                input.Equals("/exit", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(input))
            {
                continue;
            }

            if (input.Equals("/help", StringComparison.OrdinalIgnoreCase))
            {
                PrintHelp();
                continue;
            }

            if (input.Equals("/session", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"session: {_sessionId}");
                continue;
            }

            var requestId = Guid.NewGuid().ToString("n");
            var message = new ProtocolMessage(
                ChatProtocol.UserMessage,
                SessionId: _sessionId,
                MessageId: requestId,
                Role: ChatRoles.User,
                Content: input,
                Timestamp: DateTimeOffset.UtcNow);

            await SocketJsonProtocol.SendAsync(
                socket,
                message,
                cancellationToken);

            await PrintAssistantReplyAsync(
                socket,
                requestId,
                cancellationToken);
        }

        if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            await socket.CloseAsync(
                WebSocketCloseStatus.NormalClosure,
                "Client closed.",
                CancellationToken.None);
        }
    }

    private void RenderBanner()
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("Capybara.Chat TUI");
        Console.ResetColor();
        Console.WriteLine($"endpoint: {_endpoint}");
        Console.WriteLine($"session : {_sessionId}");
        Console.WriteLine("commands: /help, /session, /exit");
        Console.WriteLine();
    }

    private static async Task PrintAssistantReplyAsync(
        ClientWebSocket socket,
        string requestId,
        CancellationToken cancellationToken)
    {
        WritePrompt("assistant", ConsoleColor.Green);
        var printedAnyContent = false;

        while (socket.State == WebSocketState.Open &&
               !cancellationToken.IsCancellationRequested)
        {
            var frame = await SocketJsonProtocol.ReceiveAsync(
                socket,
                cancellationToken);

            if (frame is null)
            {
                Console.WriteLine();
                Console.WriteLine("connection closed by server.");
                return;
            }

            if (!string.Equals(frame.ReplyTo, requestId, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(
                    frame.Type,
                    ChatProtocol.AssistantDelta,
                    StringComparison.Ordinal))
            {
                Console.Write(frame.Content);
                printedAnyContent = true;
                continue;
            }

            if (string.Equals(
                    frame.Type,
                    ChatProtocol.AssistantCompleted,
                    StringComparison.Ordinal))
            {
                Console.WriteLine(printedAnyContent ? string.Empty : "(empty reply)");
                return;
            }

            if (string.Equals(
                    frame.Type,
                    ChatProtocol.Error,
                    StringComparison.Ordinal))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine(frame.Error ?? "unknown error");
                Console.ResetColor();
                return;
            }
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Commands:");
        Console.WriteLine("  /help    Show help");
        Console.WriteLine("  /session Print current session id");
        Console.WriteLine("  /exit    Close the client");
        Console.WriteLine();
    }

    private static void WritePrompt(string role, ConsoleColor color)
    {
        Console.ForegroundColor = color;
        Console.Write($"{role}> ");
        Console.ResetColor();
    }
}
