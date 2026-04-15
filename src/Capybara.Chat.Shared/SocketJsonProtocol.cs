using System.Buffers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Capybara.Chat.Shared;

public static class SocketJsonProtocol
{
    private const int BufferSize = 4096;

    public static JsonSerializerOptions SerializerOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static async Task SendAsync(
        WebSocket socket,
        ProtocolMessage message,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(message, SerializerOptions);
        var bytes = Encoding.UTF8.GetBytes(json);

        await socket.SendAsync(
            new ArraySegment<byte>(bytes),
            WebSocketMessageType.Text,
            endOfMessage: true,
            cancellationToken);
    }

    public static async Task<ProtocolMessage?> ReceiveAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        var buffer = new byte[BufferSize];

        while (true)
        {
            var result = await socket.ReceiveAsync(
                new ArraySegment<byte>(buffer),
                cancellationToken);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            writer.Write(buffer.AsSpan(0, result.Count));

            if (result.EndOfMessage)
            {
                break;
            }
        }

        try
        {
            return JsonSerializer.Deserialize<ProtocolMessage>(
                writer.WrittenSpan,
                SerializerOptions);
        }
        catch (JsonException ex)
        {
            var payload = Encoding.UTF8.GetString(writer.WrittenSpan);
            throw new InvalidDataException($"Invalid protocol frame: {payload}", ex);
        }
    }
}
