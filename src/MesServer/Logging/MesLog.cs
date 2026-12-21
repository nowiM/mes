namespace MesServer.Logging;

public enum LogKind { Collector, Api, Client, Process }

public interface IMesLog
{
    void Write(LogKind kind, string message);
}
