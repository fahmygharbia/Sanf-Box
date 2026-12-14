namespace SanfBox.Application.Ports;

public sealed class ChannelSourceException : Exception
{
    public ChannelSourceException(ChannelSourceFault fault, string message)
        : base(message) => Fault = fault;

    public ChannelSourceException(ChannelSourceFault fault, string message, Exception inner)
        : base(message, inner) => Fault = fault;

    public ChannelSourceFault Fault { get; }
}
