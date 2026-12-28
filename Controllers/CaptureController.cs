using Backend.Models;
using Backend.Services;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace Backend.Controllers;

[ApiController]
[Route("api/capture")]
public class CaptureController : ControllerBase
{
    private readonly CaptureStore _store;

    public CaptureController(CaptureStore store) => _store = store;

    [HttpGet("documents")]
    public async Task<ActionResult<List<CaptureDocument>>> GetDocuments(CancellationToken ct)
    {
        await _store.EnsureSchemaAsync(ct);
        await using var connection = await _store.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, supplier, doc_type, subject, body, amount, status, received_at
            FROM public.capture_documents
            ORDER BY received_at DESC, id DESC
            """;

        var documents = new List<CaptureDocument>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            documents.Add(ReadDocument(reader));
        return documents;
    }

    [HttpPost("documents/{id:int}/run-agent")]
    public async Task<IActionResult> RunAgent(int id, CancellationToken ct)
    {
        await _store.EnsureSchemaAsync(ct);
        await using var connection = await _store.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        CaptureDocument? document;
        await using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = """
                SELECT id, supplier, doc_type, subject, body, amount, status, received_at
                FROM public.capture_documents
                WHERE id = @id
                FOR UPDATE
                """;
            select.Parameters.AddWithValue("id", id);
            await using var reader = await select.ExecuteReaderAsync(ct);
            document = await reader.ReadAsync(ct) ? ReadDocument(reader) : null;
        }

        if (document == null)
            return NotFound(new { error = "This document was not found." });
        if (document.Status != "new")
            return Conflict(new { error = "The agent has already handled this document." });

        var decision = AgentRules.Decide(document);

        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = "UPDATE public.capture_documents SET status = @status WHERE id = @id";
            update.Parameters.AddWithValue("status", decision.Status);
            update.Parameters.AddWithValue("id", id);
            await update.ExecuteNonQueryAsync(ct);
        }

        AgentAction action;
        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO public.capture_actions (document_id, action, detail, reason)
                VALUES (@documentId, @action, @detail, @reason)
                RETURNING id, created_at
                """;
            insert.Parameters.AddWithValue("documentId", id);
            insert.Parameters.AddWithValue("action", decision.Action);
            insert.Parameters.AddWithValue("detail", decision.Detail);
            insert.Parameters.AddWithValue("reason", decision.Reason);
            await using var reader = await insert.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            action = new AgentAction(
                reader.GetInt32(0),
                id,
                decision.Action,
                decision.Detail,
                decision.Reason,
                reader.GetDateTime(1),
                document.Supplier,
                document.Subject);
        }

        await transaction.CommitAsync(ct);
        return Ok(action);
    }

    [HttpGet("actions")]
    public async Task<ActionResult<List<AgentAction>>> GetActions(CancellationToken ct)
    {
        await _store.EnsureSchemaAsync(ct);
        await using var connection = await _store.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT a.id, a.document_id, a.action, a.detail, a.reason, a.created_at, d.supplier, d.subject
            FROM public.capture_actions a
            JOIN public.capture_documents d ON d.id = a.document_id
            ORDER BY a.created_at DESC, a.id DESC
            LIMIT 200
            """;

        var actions = new List<AgentAction>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            actions.Add(new AgentAction(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetDateTime(5),
                reader.GetString(6),
                reader.GetString(7)));
        }
        return actions;
    }

    private static CaptureDocument ReadDocument(NpgsqlDataReader reader) => new(
        reader.GetInt32(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetString(4),
        reader.GetDecimal(5),
        reader.GetString(6),
        reader.GetDateTime(7));
}
