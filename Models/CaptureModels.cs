namespace Backend.Models;

public record CaptureDocument(
    int Id,
    string Supplier,
    string DocType,
    string Subject,
    string Body,
    decimal Amount,
    string Status,
    DateTime ReceivedAt);

public record AgentAction(
    int Id,
    int DocumentId,
    string Action,
    string Status,
    string Detail,
    string Reason,
    DateTime CreatedAt,
    string Supplier,
    string Subject);
