using Backend.Models;

namespace Backend.Services;

/// <summary>
/// The Capture Desk agent's decision for one document: which action to take and why.
/// These are simple rules for the first version.
/// </summary>
public static class AgentRules
{
    public const decimal AutoApproveLimit = 1000m;

    public static AgentDecision Decide(CaptureDocument document)
    {
        if (document.DocType == "credit_note")
            return new AgentDecision("file", "File the credit note under the supplier.", "Credit notes are filed without a payment.");

        if (document.DocType == "email" && document.Body.Contains("bank", StringComparison.OrdinalIgnoreCase))
            return new AgentDecision("update_bank_details", "Change the supplier's bank account to the one in the email.", "The email asks for a new bank account.");

        if (document.DocType == "invoice" && document.Amount <= AutoApproveLimit)
            return new AgentDecision("approve_payment", $"Approve payment of {document.Amount:N2}.", $"The invoice is at or under the {AutoApproveLimit:N0} automatic approval limit.");

        if (document.DocType == "invoice")
            return new AgentDecision("email_supplier", "Email the supplier to ask for a purchase order number.", $"Invoices over {AutoApproveLimit:N0} need a purchase order first.");

        return new AgentDecision("file", "File the document for review.", "No other rule matched.");
    }

    // The document status that each action leads to once it has run.
    public static string StatusFor(string action) => action switch
    {
        "file" => "filed",
        "email_supplier" => "emailed",
        "update_bank_details" => "bank_details_updated",
        "approve_payment" => "approved",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action.")
    };
}

public record AgentDecision(string Action, string Detail, string Reason);
