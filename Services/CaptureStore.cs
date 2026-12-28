using Npgsql;

namespace Backend.Services;

/// <summary>
/// Opens connections to the app's database and creates the Capture Desk tables.
/// </summary>
public class CaptureStore
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _schemaLock = new(1, 1);
    private bool _schemaReady;

    public CaptureStore(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Database connection string not found");
    }

    public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    // Runs once per process. If the database refuses (for example while it is resting), the next call tries again.
    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        if (_schemaReady) return;
        await _schemaLock.WaitAsync(ct);
        try
        {
            if (_schemaReady) return;

            await using var connection = await OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS public.capture_documents (
                    id serial PRIMARY KEY,
                    supplier text NOT NULL,
                    doc_type text NOT NULL,
                    subject text NOT NULL,
                    body text NOT NULL,
                    amount numeric(12,2) NOT NULL DEFAULT 0,
                    status text NOT NULL DEFAULT 'new',
                    received_at timestamptz NOT NULL DEFAULT now()
                );
                CREATE TABLE IF NOT EXISTS public.capture_actions (
                    id serial PRIMARY KEY,
                    document_id integer NOT NULL REFERENCES public.capture_documents(id),
                    action text NOT NULL,
                    detail text NOT NULL,
                    reason text NOT NULL,
                    created_at timestamptz NOT NULL DEFAULT now()
                );
                ALTER TABLE public.capture_actions ADD COLUMN IF NOT EXISTS status text NOT NULL DEFAULT 'done';
                """;
            await command.ExecuteNonQueryAsync(ct);

            command.CommandText = "SELECT COUNT(*) FROM public.capture_documents";
            var count = (long)(await command.ExecuteScalarAsync(ct))!;
            if (count == 0) await SeedAsync(command, ct);

            _schemaReady = true;
        }
        finally
        {
            _schemaLock.Release();
        }
    }

    private static async Task SeedAsync(NpgsqlCommand command, CancellationToken ct)
    {
        command.CommandText = """
            INSERT INTO public.capture_documents (supplier, doc_type, subject, body, amount, received_at) VALUES
            ('Harbor Paper Co.', 'invoice', 'Invoice INV-2041: paper stock', '40 cases of A4 paper. Payment within 30 days.', 1240.50, now() - interval '3 hours'),
            ('Bluefield Logistics', 'invoice', 'Invoice BL-7781: March freight', 'Freight for March deliveries. Payment within 30 days.', 5870.00, now() - interval '1 day'),
            ('Maple Print Works', 'credit_note', 'Credit note CN-118', 'Credit for 5 damaged brochure boxes.', 310.00, now() - interval '2 days'),
            ('Ostrander IT Services', 'email', 'Our new bank details', 'Hello, please change our bank account to the one below from next month. Thank you, accounts team.', 0, now() - interval '2 days'),
            ('Kestrel Cleaning Ltd', 'invoice', 'Invoice KC-0093: office cleaning', 'Monthly cleaning for March. Payment within 14 days.', 690.00, now() - interval '3 days')
            """;
        await command.ExecuteNonQueryAsync(ct);
    }
}
