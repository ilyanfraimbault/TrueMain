namespace TrueMain.Mcp;

/// <summary>A refusal or failure whose message is meant for the calling session.</summary>
public sealed class McpQueryException(string message, Exception? inner = null) : Exception(message, inner);
