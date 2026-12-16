using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using TSSC.Unified.Models;

namespace TSSC.Unified.Services;

public interface ITPNotifier
{
    /// Call after a change has been saved.
    /// fromStage = the stage that was just decided (null for submit/resubmit), decision = Approved / Rejected / Submitted / Resubmitted
    Task NotifyProgressAsync(TPRegistration reg, string? fromStage, string decision);
}

public class TPNotifier : ITPNotifier
{
    private readonly AppdbContext _db;
    private readonly UserManager<AppUser> _users;
    private readonly EmailService _email;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<TPNotifier> _log;

    public TPNotifier(AppdbContext db, UserManager<AppUser> users, EmailService email,
                      IWebHostEnvironment env, IConfiguration config, ILogger<TPNotifier> log)
    { _db = db; _users = users; _email = email; _env = env; _config = config; _log = log; }

    public async Task NotifyProgressAsync(TPRegistration reg, string? fromStage, string decision)
    {
        try
        {
            if (decision == "Rejected")
            {
                if (fromStage == "FINANCE_CERTIFICATE")
                    await ToTpAsync(reg, "TP_PAYMENT_REJECTED", "tp-payment-rejected.html",
                        $"Payment not accepted: Application #{reg.Id}",
                        new()
                        {
                            ["Remarks"] = Enc(reg.FinanceCertificate_Remarks),
                            ["ButtonUrl"] = Link($"TP/Registration/Details/{reg.Id}")
                        });
                else
                    await ToTpAsync(reg, "TP_REJECTED", "tp-rejected.html",
                        $"Action required: Application #{reg.Id} needs correction",
                        new()
                        {
                            ["Remarks"] = Enc(RemarksFor(reg, fromStage)),
                            ["ButtonUrl"] = Link($"TP/Registration/Edit/{reg.Id}")
                        });
                return;
            }

            switch (reg.CurrentStage)
            {
                case "PAYMENT_PROCESS":      // CEO approved
                    await ToTpAsync(reg, "TP_PAYMENT_DUE", "tp-payment-due.html",
                        $"Approved: please pay the affiliation fee (Application #{reg.Id})",
                        new()
                        {
                            ["Amount"] = Money(reg.MembershipFee),
                            ["ValidityYears"] = (reg.MembershipDurationYears ?? 1).ToString(),
                            ["ButtonUrl"] = Link($"TP/Registration/Details/{reg.Id}")
                        });
                    break;

                case "FINANCE_CERTIFICATE":  // TP has paid
                    await ToStaffAsync(reg);
                    await ToTpAsync(reg, "TP_PAYMENT_RECEIVED", "tp-payment-received.html",
                        $"Payment received: Application #{reg.Id}",
                        PaymentVars(reg, "Payment received",
                            "We have received your payment. Our finance team is now confirming it."));
                    break;

                case "AFFILIATIONS_VERIFY":  // Finance confirmed
                    await ToStaffAsync(reg);
                    await ToTpAsync(reg, "TP_PAYMENT_CONFIRMED", "tp-payment-received.html",
                        $"Payment confirmed: Application #{reg.Id}",
                        PaymentVars(reg, "Payment confirmed",
                            "Your payment has been confirmed and your invoice is ready. Final verification is in progress."));
                    break;

                case "COMPLETED":            // affiliated
                    var (from, to) = Period(reg);
                    await ToTpAsync(reg, "TP_AFFILIATED", "tp-affiliated.html",
                        $"Congratulations: {reg.OrganizationName} is now affiliated with TSSC",
                        new()
                        {
                            ["ValidFrom"] = from.ToString("dd MMM yyyy"),
                            ["ValidTo"] = to.ToString("dd MMM yyyy"),
                            ["CertificateId"] = $"TP-{reg.Id:D5}",
                            ["ButtonUrl"] = Link($"TP/Registration/DownloadCertificate/{reg.Id}")
                        });
                    break;

                default:                     // any staff stage (also submit and resubmit)
                    await ToStaffAsync(reg);
                    break;
            }
        }
        catch (Exception ex)
        {
            // An email problem must never break an approval
            _log.LogError(ex, "Notification failed for TP {Id}", reg.Id);
        }
    }

    // ---------------- staff ----------------

    private async Task ToStaffAsync(TPRegistration reg)
    {
        var rows = await _db.TPWorkflowApprovers
            .Where(x => x.IsActive && x.StageCode == reg.CurrentStage).ToListAsync();
        if (rows.Count == 0) return;

        var ids = new HashSet<string>();
        foreach (var r in rows)
        {
            if (string.Equals(r.ApproverType, "System", StringComparison.OrdinalIgnoreCase)) continue;

            if (string.Equals(r.ApproverType, "User", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(r.ApplicationUserId))
                ids.Add(r.ApplicationUserId);

            if (string.Equals(r.ApproverType, "Role", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(r.RoleName))
                foreach (var u in await _users.GetUsersInRoleAsync(r.RoleName)) ids.Add(u.Id);
        }

        // The Regional stage belongs only to the person it was assigned to
        if (reg.CurrentStage == "REGIONAL")
        {
            ids.Clear();
            if (!string.IsNullOrEmpty(reg.AssignedRegionalUserId)) ids.Add(reg.AssignedRegionalUserId);
        }
        //Added for Flow Version 3
        //if (reg.CurrentStage == "AFFILIATIONS_ASSIGN" && !string.IsNullOrEmpty(reg.IndependentOwnerUserId))
        //{
        //    ids.Clear();
        //    ids.Add(reg.IndependentOwnerUserId);
        //}
        if ((reg.CurrentStage is "AFFILIATIONS_ASSIGN" or "AFFILIATIONS_VERIFY")
            && !string.IsNullOrEmpty(reg.IndependentOwnerUserId))
        {
            ids.Clear();
            ids.Add(reg.IndependentOwnerUserId);
        }
        if (ids.Count == 0) return;

        var people = await _users.Users.Where(u => ids.Contains(u.Id)).ToListAsync();
        var names = await _db.Employee.AsNoTracking()
            .Where(e => e.ApplicationUserId != null && ids.Contains(e.ApplicationUserId))
            .ToDictionaryAsync(e => e.ApplicationUserId!, e => e.FirstName);

        var stageName = rows.First().StageName;

        foreach (var p in people.Where(p => !string.IsNullOrWhiteSpace(p.Email)))
        {
            await SendAsync(reg.Id, $"STAFF_{reg.CurrentStage}", p.Email!, "stage-pending-action.html",
                $"[Action required] TP #{reg.Id} {reg.OrganizationName}: {stageName}",
                new()
                {
                    ["Name"] = Enc(names.GetValueOrDefault(p.Id) ?? p.UserName),
                    ["StageName"] = Enc(stageName),
                    ["OrganizationName"] = Enc(reg.OrganizationName),
                    ["ApplicationId"] = reg.Id.ToString(),
                    ["SubmittedOn"] = Ist(reg.CreatedOn).ToString("dd MMM yyyy"),
                    ["ButtonUrl"] = Link($"HRMS/TPRegistration/Details/{reg.Id}")
                });
        }
    }

    // ---------------- TP ----------------

    private Task ToTpAsync(TPRegistration reg, string evt, string template, string subject,
                           Dictionary<string, string> vars)
    {
        vars["Name"] = Enc(reg.AuthorizedSignatoryName);
        vars["OrganizationName"] = Enc(reg.OrganizationName);
        vars["ApplicationId"] = reg.Id.ToString();
        return SendAsync(reg.Id, evt, reg.Email, template, subject, vars);
    }

    private Dictionary<string, string> PaymentVars(TPRegistration reg, string headline, string message) => new()
    {
        ["Headline"] = headline,
        ["Message"] = message,
        ["Amount"] = Money(reg.MembershipFee),
        ["TransactionId"] = Enc(reg.PayUTransactionId ?? reg.PaymentTransactionId ?? "-"),
        ["PaidOn"] = reg.PaymentProcess_Date.HasValue
            ? Ist(reg.PaymentProcess_Date.Value).ToString("dd MMM yyyy, hh:mm tt") : "-",
        ["ButtonUrl"] = Link($"TP/Registration/Details/{reg.Id}")
    };

    // ---------------- sending + log ----------------

    private async Task SendAsync(int regId, string evt, string to, string template, string subject,
                                 Dictionary<string, string> vars)
    {
        // Skip if the same email went to the same person in the last 10 minutes (double callbacks, retries)
        var since = DateTime.UtcNow.AddMinutes(-10);
        if (await _db.TPEmailLogs.AnyAsync(x => x.TPRegistrationId == regId && x.EventCode == evt
                                             && x.Recipient == to && x.Sent && x.CreatedOn > since))
            return;

        var path = Path.Combine(_env.WebRootPath, "emailtemplates", template);
        var log = new TPEmailLog { TPRegistrationId = regId, EventCode = evt, Recipient = to };
        try
        {
            await _email.SendEmailAsync(to, subject, path, vars);
            log.Sent = true;
        }
        catch (Exception ex)
        {
            log.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            _log.LogError(ex, "Email {Evt} to {To} failed", evt, to);
        }
        _db.TPEmailLogs.Add(log);
        await _db.SaveChangesAsync();
    }

    // ---------------- helpers ----------------

    private string Link(string path) => $"{_config["AppSettings:AbsPath"]!.TrimEnd('/')}/{path}";
    private static string Enc(string? s) => WebUtility.HtmlEncode(s ?? "");
    private static string Money(decimal? v) =>
        v.HasValue ? "Rs. " + v.Value.ToString("N0", new System.Globalization.CultureInfo("en-IN")) : "-";

    private static DateTime Ist(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(
        DateTime.SpecifyKind(utc, DateTimeKind.Utc),
        TimeZoneInfo.FindSystemTimeZoneById("India Standard Time")); // "Asia/Kolkata" on Linux

    // Same rule as DownloadCertificate
    private static (DateTime From, DateTime To) Period(TPRegistration r)
    {
        var start = Ist(r.CertificateIssuance_Date ?? r.UpdatedOn ?? r.CreatedOn).Date;
        var years = r.MembershipDurationYears is > 0 ? r.MembershipDurationYears.Value : 1;
        return (start, start.AddYears(years).AddDays(-1));
    }

    private static string? RemarksFor(TPRegistration r, string? stage) => stage switch
    {
        "AFFILIATIONS_ASSIGN" => r.Affiliations_Remarks,
        "REGIONAL" => r.Regional_Head_Remarks,
        "FINANCE" => r.Finance_Remarks,
        "VERTICAL_HEAD" => r.Vertical_Head_Remarks,
        "SENIOR_REVIEWER_1" => r.SeniorReviewer1_Remarks,
        "SENIOR_REVIEWER_2" => r.SeniorReviewer2_Remarks,
        "CEO" => r.CEO_Remarks,
        "AFFILIATIONS_VERIFY" => r.AffiliationsVerify_Remarks,
        _ => null
    };
}
