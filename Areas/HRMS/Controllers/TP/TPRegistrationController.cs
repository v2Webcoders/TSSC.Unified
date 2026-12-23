using AspNetCore.ReportingServices.ReportProcessing.ReportObjectModel;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;
using System.IO.Compression;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Rendering;
using TSSC.Unified.Services;

namespace TSSC.Unified.Areas.HRMS.Controllers.TP
{
    [Area("HRMS")]
    public class TPRegistrationController : Controller
    {
        private readonly AppdbContext _context;
        private readonly UserManager<AppUser> _userManager;
        private readonly IWebHostEnvironment _environment;
        private readonly ITPNotifier _tpNotifier;
        public TPRegistrationController(
        AppdbContext context,
        UserManager<AppUser> userManager,
        IWebHostEnvironment environment,
        ITPNotifier tpNotifier)
        {
            _context = context;
            _userManager = userManager;
            _environment = environment;
            _tpNotifier = tpNotifier;
        }

        public async Task<IActionResult> Index(string tab = "pending")
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Unauthorized();

            tab = (tab ?? "pending").ToLowerInvariant();
            if (tab != "pending" && tab != "approved" && tab != "rejected")
                tab = "pending";

            var userId = user.Id;
            var roles = await _userManager.GetRolesAsync(user);

            var approvers = await _context.TPWorkflowApprovers
                .Where(x => x.IsActive)
                .ToListAsync();

            var assignedStageCodes = approvers
                .Where(x =>
                    (x.ApproverType == "User" && x.ApplicationUserId == userId) ||
                    (x.ApproverType == "Role" && x.RoleName != null && roles.Contains(x.RoleName)))
                .Select(x => x.StageCode)
                .Distinct()
                .ToList();

            // An employee who has been assigned any registration acts as Regional approver
            bool hasAnyAssignment = await _context.TPRegistrations
                .AnyAsync(x => x.AssignedRegionalUserId == userId);

            if (hasAnyAssignment && !assignedStageCodes.Contains("REGIONAL"))
                assignedStageCodes.Add("REGIONAL");

            if (!assignedStageCodes.Any())
                return Forbid();

            IQueryable<TPRegistration> query = _context.TPRegistrations;

            if (tab == "pending")
            {
                // Regional is special: only registrations assigned to this user
                bool hasRegional = assignedStageCodes.Contains("REGIONAL");
                var otherStages = assignedStageCodes.Where(c => c != "REGIONAL").ToList();

                ///// 15-12-26 Commented to activate OwnereId Filter
                //query = query.Where(x =>
                //x.OverallApprovalStatus != "Approved" &&
                //x.OverallApprovalStatus != "Rejected" &&
                //(
                //    (x.CurrentStage != null && otherStages.Contains(x.CurrentStage)
                //        && (x.CurrentStage != "AFFILIATIONS_ASSIGN"
                //            || x.IndependentOwnerUserId == null
                //            || x.IndependentOwnerUserId == userId)) ||
                //    (hasRegional && x.CurrentStage == "REGIONAL" && x.AssignedRegionalUserId == userId)
                //));

                var affStages = new[] { "AFFILIATIONS_ASSIGN", "AFFILIATIONS_VERIFY" };

                query = query.Where(x =>
                    x.OverallApprovalStatus != "Approved" &&
                    x.OverallApprovalStatus != "Rejected" &&
                    (
                        (x.CurrentStage != null && otherStages.Contains(x.CurrentStage)
                            && (!affStages.Contains(x.CurrentStage) || x.IndependentOwnerUserId == userId)) ||
                        (hasRegional && x.CurrentStage == "REGIONAL" && x.AssignedRegionalUserId == userId)
                    ));
            }
            else
            {
                var status = tab == "approved" ? "Approved" : "Rejected";

                bool hasAffilAssign = assignedStageCodes.Contains("AFFILIATIONS_ASSIGN");
                bool hasRegional = assignedStageCodes.Contains("REGIONAL");
                bool hasFinance = assignedStageCodes.Contains("FINANCE");
                bool hasVertical = assignedStageCodes.Contains("VERTICAL_HEAD");
                bool hasSenior1 = assignedStageCodes.Contains("SENIOR_REVIEWER_1");
                bool hasSenior2 = assignedStageCodes.Contains("SENIOR_REVIEWER_2");
                bool hasCeo = assignedStageCodes.Contains("CEO");
                bool hasFinCert = assignedStageCodes.Contains("FINANCE_CERTIFICATE");
                bool hasAffilVerify = assignedStageCodes.Contains("AFFILIATIONS_VERIFY");
                //bool hasCertIssue = assignedStageCodes.Contains("CERTIFICATE_ISSUANCE");

                query = query.Where(x =>
                    (hasAffilAssign && x.Affiliations_Status == status && x.IndependentOwnerUserId == userId) ||
                    (hasRegional && x.Regional_Head_Status == status && x.AssignedRegionalUserId == userId) ||
                    (hasFinance && x.Finance_Status == status) ||
                    (hasVertical && x.Vertical_Head_Status == status) ||
                    (hasSenior1 && x.SeniorReviewer1_Status == status) ||
                    (hasSenior2 && x.SeniorReviewer2_Status == status) ||
                    (hasCeo && x.CEO_Status == status) ||
                    (hasFinCert && (x.FinanceCertificate_Status == status ||
               (tab == "rejected" && x.FinanceCertificate_Status == "Returned"))) ||
                    (hasAffilVerify && x.AffiliationsVerify_Status == status && x.IndependentOwnerUserId == userId));
            }

            var registrations = await query
    .AsNoTracking()
    .OrderByDescending(x => x.CreatedOn)
    .Select(x => new TPRegistrationListVM
    {
        Id = x.Id,
        OrganizationName = x.OrganizationName,
        OrganizationType = x.OrganizationType,
        RegistrationNumber = x.RegistrationNumber,
        AuthorizedSignatoryName = x.AuthorizedSignatoryName,
        Designation = x.Designation,
        Email = x.Email,
        MobileNumber = x.MobileNumber,
        CreatedOn = x.CreatedOn,
        Status = x.Status,

        RegistrationRoute = x.RegistrationRoute,
        ReferredRegionalUserId = x.ReferredRegionalUserId,

        AssignedRegionalUserId = x.AssignedRegionalUserId,

        Affiliations_Status = x.Affiliations_Status,
        Affiliations_Date = x.Affiliations_Date,
        Regional_Head_Status = x.Regional_Head_Status,
        Regional_Head_Date = x.Regional_Head_Date,
        Finance_Status = x.Finance_Status,
        Finance_Date = x.Finance_Date,
        Vertical_Head_Status = x.Vertical_Head_Status,
        Vertical_Head_Date = x.Vertical_Head_Date,
        SeniorReviewer1_Status = x.SeniorReviewer1_Status,
        SeniorReviewer1_Date = x.SeniorReviewer1_Date,
        SeniorReviewer2_Status = x.SeniorReviewer2_Status,
        SeniorReviewer2_Date = x.SeniorReviewer2_Date,
        CEO_Status = x.CEO_Status,
        CEO_Date = x.CEO_Date,
        PaymentProcess_Status = x.PaymentProcess_Status,
        PaymentProcess_Date = x.PaymentProcess_Date,
        FinanceCertificate_Status = x.FinanceCertificate_Status,
        FinanceCertificate_Date = x.FinanceCertificate_Date,
        AffiliationsVerify_Status = x.AffiliationsVerify_Status,
        AffiliationsVerify_Date = x.AffiliationsVerify_Date,
        CertificateIssuance_Status = x.CertificateIssuance_Status,
        CertificateIssuance_Date = x.CertificateIssuance_Date,

        CurrentStage = x.CurrentStage
    })
    .ToListAsync();
            // NEW: fill assignee names with one query
            var assignedIds = registrations
                .Where(r => !string.IsNullOrEmpty(r.AssignedRegionalUserId))
                .Select(r => r.AssignedRegionalUserId!)
                .Distinct()
                .ToList();

            if (assignedIds.Any())
            {
                var employees = await _context.Employee
                    .AsNoTracking()
                    .Where(e => e.ApplicationUserId != null && assignedIds.Contains(e.ApplicationUserId))
                    .Select(e => new { e.ApplicationUserId, e.FirstName, e.LastName })
                    .ToListAsync();

                var names = employees.ToDictionary(
                    e => e.ApplicationUserId!,
                    e => $"{e.FirstName} {e.LastName}".Trim());

                // Fallback to the login name if there is no Employee row
                var missing = assignedIds.Where(i => !names.ContainsKey(i)).ToList();
                foreach (var uid in missing)
                {
                    var u = await _userManager.FindByIdAsync(uid);
                    names[uid] = u?.UserName ?? "-";
                }

                foreach (var r in registrations)
                    if (r.AssignedRegionalUserId != null &&
                        names.TryGetValue(r.AssignedRegionalUserId, out var n))
                        r.AssignedRegionalName = n;
            }

            ViewBag.CurrentTab = tab;
            return View(registrations);
        }


        private static bool IsAssigned(TPWorkflowApprover a, AppUser user, IList<string> roles) =>
    (string.Equals(a.ApproverType, "User", StringComparison.OrdinalIgnoreCase)
        && a.ApplicationUserId == user.Id)
    || (string.Equals(a.ApproverType, "Role", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(a.RoleName) && roles.Contains(a.RoleName));

        public async Task<IActionResult> Details(int id)
        {
            var registration = await _context.TPRegistrations
                .Include(x => x.Documents)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (registration == null) return NotFound();

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            var employee = await _context.Employee
                .FirstOrDefaultAsync(x => x.ApplicationUserId == user.Id);
            if (employee == null) return Forbid();

            var roles = await _userManager.GetRolesAsync(user);

            var userRoles = roles;   // already loaded in Details
            bool canSeeInvoice =
                userRoles.Contains("AffiliationTeam")
                || userRoles.Contains("Finance")
                || await _context.TPWorkflowApprovers.AnyAsync(a =>
                       a.IsActive && a.ApproverType == "User" && a.ApplicationUserId == user.Id
                       && (a.StageCode == "FINANCE" || a.StageCode == "FINANCE_CERTIFICATE"));

            ViewBag.CanSeeInvoice = canSeeInvoice;

            //var current = await _context.TPWorkflowApprovers
            //    .FirstOrDefaultAsync(x => x.StageCode == registration.CurrentStage && x.IsActive);

            // Regional stage: the assignment itself is the permission.
            // All other stages: must match the approver row (role or user).

            //COMMENTED DUE TO ERROR WHEN COMPLETED STAGE 16-12-26/////////////////
            //var stage = current.StageCode;
            //bool ownerOk = stage is not ("AFFILIATIONS_ASSIGN" or "AFFILIATIONS_VERIFY")
            //   || registration.IndependentOwnerUserId == user.Id;
            //bool canAct = current != null
            //    && !string.Equals(current.ApproverType, "System", StringComparison.OrdinalIgnoreCase)
            //    && (registration.CurrentStage == "REGIONAL"
            //        ? registration.AssignedRegionalUserId == user.Id
            //        : IsAssigned(current, user, roles) && ownerOk);
            ///////////////////////////////////////////////////////////



            //CORRECTED CODE 16-12-26 FOR COMPLETED STAGE
            var current = await _context.TPWorkflowApprovers
            .FirstOrDefaultAsync(x => x.StageCode == registration.CurrentStage && x.IsActive);

            var stageCode = registration.CurrentStage ?? "";
            bool isCompleted = stageCode == "COMPLETED" || current == null;

            bool ownerOk = stageCode is not ("AFFILIATIONS_ASSIGN" or "AFFILIATIONS_VERIFY")
                           || registration.IndependentOwnerUserId == user.Id;

            bool canAct = !isCompleted
                && !string.Equals(current!.ApproverType, "System", StringComparison.OrdinalIgnoreCase)
                && (stageCode == "REGIONAL"
                    ? registration.AssignedRegionalUserId == user.Id
                    : IsAssigned(current, user, roles) && ownerOk);

            ViewBag.CanAct = canAct;


            // Dropdown for Affiliations: employees of the Regional department
            if (canAct && registration.CurrentStage == "AFFILIATIONS_ASSIGN")
            {
                //ViewBag.RegionalUsers = (await GetRegionalEmployeesAsync())
                //    .Select(x => new SelectListItem(x.Name, x.UserId))
                //    .ToList();
                ViewBag.RegionalUsers = (await GetRegionalEmployeesAsync())
                .Select(x => new SelectListItem(x.Name, x.UserId)
                {
                    Group = new SelectListGroup { Name = x.Region }
                }).ToList();
            }

            // Show who it is assigned to (employee name, falling back to login name)
            if (!string.IsNullOrEmpty(registration.AssignedRegionalUserId))
            {
                var assignee = await _context.Employee
                    .AsNoTracking()
                    .Where(e => e.ApplicationUserId == registration.AssignedRegionalUserId)
                    .Select(e => new { e.FirstName, e.LastName, e.EmployeeCode })
                    .FirstOrDefaultAsync();

                ViewBag.AssignedRegionalName = assignee != null
                    ? $"{assignee.FirstName} {assignee.LastName} ({assignee.EmployeeCode})".Trim()
                    : (await _userManager.FindByIdAsync(registration.AssignedRegionalUserId))?.UserName;
            }

            return View(registration);
        }

        //private async Task<List<(string UserId, string Name)>> GetRegionalEmployeesAsync()
        //{
        //    var regionalDeptId = 24;

        //    var list = await _context.Employee
        //        .AsNoTracking()
        //        .Where(e => e.IsActive
        //                 && e.DepartmentId == regionalDeptId
        //                 && e.ApplicationUserId != null)
        //        .OrderBy(e => e.FirstName)
        //        .Select(e => new { e.ApplicationUserId, e.FirstName, e.LastName, e.EmployeeCode })
        //        .ToListAsync();

        //    return list
        //        .Select(e => (e.ApplicationUserId!, $"{e.FirstName} {e.LastName} ({e.EmployeeCode})".Trim()))
        //        .ToList();
        //}
        private async Task<List<(string UserId, string Name, string Region)>> GetRegionalEmployeesAsync()
        {
            var list = await _context.Employee
                .AsNoTracking()
                .Where(e => e.Region != null && e.ApplicationUserId != null)
                .OrderBy(e => e.Region).ThenBy(e => e.FirstName)
                .Select(e => new { e.ApplicationUserId, e.FirstName, e.LastName, e.EmployeeCode, e.Region })
                .ToListAsync();

            return list.Select(e => (
                e.ApplicationUserId!,
                $"{e.FirstName} {e.LastName} ({e.EmployeeCode})".Trim(),
                e.Region!)).ToList();
        }
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Decide(int id, string decision, string? remarks,
                                                string? assignedRegionalUserId)
        {
            if (decision is not ("Approved" or "Rejected")) return BadRequest();

            var user = await _userManager.GetUserAsync(User);

            if (user == null) return Unauthorized();

            var reg = await _context.TPRegistrations.FirstOrDefaultAsync(x => x.Id == id);
            if (reg == null) return NotFound();

            if (reg.OverallApprovalStatus == "Rejected" || reg.CurrentStage == "COMPLETED")
                return Forbid();

            var stages = await _context.TPWorkflowApprovers
                .Where(x => x.IsActive).OrderBy(x => x.SequenceNo).ToListAsync();

            var current = stages.FirstOrDefault(x => x.StageCode == reg.CurrentStage);
            if (current == null || string.Equals(current.ApproverType, "System",
                    StringComparison.OrdinalIgnoreCase))
                return Forbid();   // payment is done by the TP, not an approver

            var roles = await _userManager.GetRolesAsync(user);
            var stage = current.StageCode;

            // Regional stage: the assignment itself is the permission.
            // All other stages: must match the approver row (role or user).
            //bool allowed = stage == "REGIONAL"
            //    ? reg.AssignedRegionalUserId == user.Id
            //    : IsAssigned(current, user, roles);

            bool ownerOk = stage is not ("AFFILIATIONS_ASSIGN" or "AFFILIATIONS_VERIFY")
               || reg.IndependentOwnerUserId == user.Id;

            bool allowed = stage == "REGIONAL"
                ? reg.AssignedRegionalUserId == user.Id
                : IsAssigned(current, user, roles) && ownerOk;

            if (!allowed) return Forbid();

            var employee = await _context.Employee.FirstOrDefaultAsync(x => x.ApplicationUserId == user.Id);
            if (employee == null) return Forbid();

            var approvedBy = $"{employee.FirstName} {employee.LastName}".Trim() + $" ({employee.EmployeeCode})";
            var now = DateTime.UtcNow;

            // Only an undecided stage can be processed (null counts as Pending)
            //var existing = GetStageStatus(reg, stage);
            //if (!string.IsNullOrEmpty(existing) &&
            //    !string.Equals(existing, "Pending", StringComparison.OrdinalIgnoreCase))
            //    return Forbid();
            var existing = GetStageStatus(reg, stage);
            if (!string.IsNullOrEmpty(existing) &&
                !string.Equals(existing, "Pending", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(existing, "Returned", StringComparison.OrdinalIgnoreCase))
                return Forbid();

            if (decision == "Rejected" && string.IsNullOrWhiteSpace(remarks))
            {
                TempData["error"] = "Remarks are required for rejection.";
                return RedirectToAction(nameof(Details), new { id });
            }

            // ----- stage specific rules -----
            //if (stage == "AFFILIATIONS_ASSIGN" && decision == "Approved")
            if (stage == "AFFILIATIONS_ASSIGN" && decision == "Approved" &&
            string.IsNullOrEmpty(reg.AssignedRegionalUserId))
            {
                //V1
                //if (string.IsNullOrEmpty(assignedRegionalUserId) ||
                //    !(await _userManager.GetUsersInRoleAsync("RegionalHead"))
                //        .Any(u => u.Id == assignedRegionalUserId))
                //{
                //    TempData["error"] = "Select a valid Regional user.";
                //    return RedirectToAction(nameof(Details), new { id });
                //}
                //reg.AssignedRegionalUserId = assignedRegionalUserId;
                //reg.AssignedRegionalOn = now;

                if (string.IsNullOrEmpty(assignedRegionalUserId) ||
                !(await GetRegionalEmployeesAsync()).Any(x => x.UserId == assignedRegionalUserId))
                {
                    TempData["error"] = "Select a valid Regional employee.";
                    return RedirectToAction(nameof(Details), new { id });
                }
                reg.AssignedRegionalUserId = assignedRegionalUserId;
                reg.AssignedRegionalOn = now;
            }

            if (stage == "FINANCE_CERTIFICATE")
            {
                bool hasPendingManualProof =
                    !string.IsNullOrWhiteSpace(reg.PaymentProofFileName) &&
                    string.Equals(reg.PaymentProofStatus, "Pending",
                        StringComparison.OrdinalIgnoreCase);

                bool hasSuccessfulOnlinePayment =
                    string.Equals(reg.PayUStatus, "Success",
                        StringComparison.OrdinalIgnoreCase);

                if (!hasPendingManualProof && !hasSuccessfulOnlinePayment)
                {
                    TempData["error"] = "No pending manual payment proof or successful online payment found.";
                    return RedirectToAction(nameof(Details), new { id });
                }
            }

            SetStageDecision(reg, stage, decision, remarks, approvedBy, now);

            if (stage == "AFFILIATIONS_VERIFY" && decision == "Approved")
            {
                reg.CertificateIssuance_Status = "Approved";
                reg.CertificateIssuance_Remarks = "Certificate issued after Affiliations verification.";
                reg.CertificateIssuance_ApprovedBy = approvedBy;
                reg.CertificateIssuance_Date = now;
            }

            // ----- move the workflow -----
            if (decision == "Rejected" && stage == "FINANCE_CERTIFICATE")
            {
                // Payment rejected: send back to TP for payment again
                if (!string.IsNullOrWhiteSpace(reg.PaymentProofFileName))
                {
                    reg.PaymentProofStatus = "Rejected";
                }
                reg.PayUStatus = "Returned";
                reg.FinanceCertificate_Status = "Returned";
                reg.PaymentProcess_Status = "Pending";
                reg.CurrentStage = "PAYMENT_PROCESS";
            }
            //else if (decision == "Rejected")
            //{
            //    reg.OverallApprovalStatus = "Rejected";
            //    reg.Status = "Rejected";
            //    reg.OverallApprovalStatusUpdatedOn = now;
            //}
            else if (decision == "Rejected")
            {
                reg.OverallApprovalStatus = "Rejected";
                reg.Status = "Rejected";
                reg.RejectedStage = stage;
                reg.OverallApprovalStatusUpdatedOn = now;
                _context.TPRejectionLogs.Add(new TPRejectionLog
                {
                    TPRegistrationId = reg.Id,
                    StageCode = stage,
                    Remarks = remarks,
                    RejectedBy = approvedBy,
                    RejectedOn = now
                });
            }
            else
            {
                if (stage == "FINANCE_CERTIFICATE")
                {
                    // Finance has verified the payment
                    if (!string.IsNullOrWhiteSpace(reg.PaymentProofFileName))
                    {
                        reg.PaymentProofStatus = "Verified";
                    }

                    reg.PaymentProcess_Status = "Approved";
                    reg.PaymentProcess_Date ??= now;

                    await GenerateInvoiceAsync(reg, approvedBy);
                }
                if (stage == "AFFILIATIONS_VERIFY")
                {
                    reg.CertificateIssuance_Status = "Approved";
                    reg.CertificateIssuance_Remarks = "Certificate issued after Affiliations verification.";
                    reg.CertificateIssuance_ApprovedBy = approvedBy;
                    reg.CertificateIssuance_Date = now;
                }
                //Commented on 14-12-26 V1
                //var next = stage == "AFFILIATIONS_VERIFY"
                //? "COMPLETED"
                //: stages.FirstOrDefault(x => x.SequenceNo > current.SequenceNo)?.StageCode ?? "COMPLETED";
                //reg.CurrentStage = next;

                //Commented on 15-12-26 V2
                //var entryStage = reg.RegistrationRoute == "Referral" ? "REGIONAL" : "AFFILIATIONS_ASSIGN";

                //string next;
                //if (!string.IsNullOrEmpty(reg.ResumeStage) && stage == entryStage)
                //{
                //    next = reg.ResumeStage;          // jump to the recorded stage
                //    reg.ResumeStage = null;
                //}
                //else
                //{
                //    next = stage == "AFFILIATIONS_VERIFY" ? "COMPLETED"
                //         : stages.FirstOrDefault(x => x.SequenceNo > current.SequenceNo)?.StageCode ?? "COMPLETED";
                //}
                //if (next == "COMPLETED")
                //{
                //    reg.OverallApprovalStatus = "Approved";
                //    reg.Status = "Approved";
                //}
                //else
                //{
                //    reg.OverallApprovalStatus = "In_Progress";
                //    reg.Status = "Under Review";
                //}
                //reg.CurrentStage = next;

                //ADDED ON 15-12-26 V3
                var regionalSeq = stages.First(s => s.StageCode == "REGIONAL").SequenceNo;
                var afterRegional = stages.First(s => s.SequenceNo > regionalSeq).StageCode;   // FINANCE
                bool referral = reg.RegistrationRoute == "Referral";
                var entryStage = referral ? "REGIONAL" : "AFFILIATIONS_ASSIGN";

                //string next;
                //if (!string.IsNullOrEmpty(reg.ResumeStage) && stage == entryStage)
                //{
                //    next = reg.ResumeStage;                 // resubmission: jump to the recorded stage
                //    reg.ResumeStage = null;
                //}
                //else if (stage == "AFFILIATIONS_VERIFY")
                //    next = "COMPLETED";
                //else if (referral && stage == "REGIONAL")
                //    next = "AFFILIATIONS_ASSIGN";           // Referral: Regional, then Nitin
                //else if (referral && stage == "AFFILIATIONS_ASSIGN")
                //    next = afterRegional;                   // Referral: Nitin, then Finance Head
                //else
                //    next = stages.FirstOrDefault(x => x.SequenceNo > current.SequenceNo)?.StageCode ?? "COMPLETED";

                string next;
                if (stage == "REGIONAL" && !string.IsNullOrEmpty(reg.ResumeStage))
                {
                    next = reg.ResumeStage;              // resubmission: straight to the rejected stage
                    reg.ResumeStage = null;
                }
                else if (stage == "AFFILIATIONS_VERIFY") next = "COMPLETED";
                else if (referral && stage == "REGIONAL")
                    next = reg.Affiliations_Status == "Approved" ? afterRegional : "AFFILIATIONS_ASSIGN";
                else if (referral && stage == "AFFILIATIONS_ASSIGN") next = afterRegional;
                else next = stages.FirstOrDefault(x => x.SequenceNo > current.SequenceNo)?.StageCode ?? "COMPLETED";
                reg.CurrentStage = next;
                if (next == "COMPLETED")
                {
                    reg.OverallApprovalStatus = "Approved";
                    reg.Status = "Approved";
                }
                else
                {
                    reg.OverallApprovalStatus = "In_Progress";
                    reg.Status = "Under Review";
                }
                reg.OverallApprovalStatusUpdatedOn = now;
            }

            reg.UpdatedOn = now;
            await _context.SaveChangesAsync();

            await _tpNotifier.NotifyProgressAsync(reg, stage, decision);

            string successMessage;

            if (decision == "Rejected")
            {
                successMessage = stage == "FINANCE_CERTIFICATE"
                    ? "Payment rejected. The TP can submit payment again."
                    : "Registration rejected.";
            }
            else if (stage == "AFFILIATIONS_ASSIGN")
            {
                var regionalName = (await _userManager.FindByIdAsync(reg.AssignedRegionalUserId!))?.UserName;
                successMessage = $"Registration assigned to {regionalName ?? "the Regional user"} successfully.";
            }
            else if (stage == "FINANCE_CERTIFICATE")
            {
                successMessage = "Payment verified and invoice generated successfully.";
            }
            else if (stage == "AFFILIATIONS_VERIFY")   // <-- NEW
            {
                successMessage = "Verified. The certificate is now available to the TP.";
            }
            else if (stage == "CERTIFICATE_ISSUANCE")
            {
                successMessage = "Certificate issued. The registration is complete.";
            }
            else
            {
                successMessage = "Approved successfully.";
            }

            TempData["success"] = successMessage;
            return Redirect(Url.Action(nameof(Details), new { id }) + "#approval-workflow");
        }

        private static string? GetStageStatus(TPRegistration r, string stage) => stage switch
        {
            "AFFILIATIONS_ASSIGN" => r.Affiliations_Status,
            "REGIONAL" => r.Regional_Head_Status,
            "FINANCE" => r.Finance_Status,
            "VERTICAL_HEAD" => r.Vertical_Head_Status,
            "SENIOR_REVIEWER_1" => r.SeniorReviewer1_Status,
            "SENIOR_REVIEWER_2" => r.SeniorReviewer2_Status,
            "CEO" => r.CEO_Status,
            "FINANCE_CERTIFICATE" => r.FinanceCertificate_Status,
            "AFFILIATIONS_VERIFY" => r.AffiliationsVerify_Status,
            "CERTIFICATE_ISSUANCE" => r.CertificateIssuance_Status,
            _ => null
        };

        private static void SetStageDecision(TPRegistration r, string stage, string d,
                                             string? remarks, string by, DateTime now)
        {
            switch (stage)
            {
                case "AFFILIATIONS_ASSIGN": r.Affiliations_Status = d; r.Affiliations_Remarks = remarks; r.Affiliations_ApprovedBy = by; r.Affiliations_Date = now; break;
                case "REGIONAL": r.Regional_Head_Status = d; r.Regional_Head_Remarks = remarks; r.Regional_Head_ApprovedBy = by; r.Regional_Head_Date = now; break;
                case "FINANCE": r.Finance_Status = d; r.Finance_Remarks = remarks; r.Finance_ApprovedBy = by; r.Finance_Date = now; break;
                case "VERTICAL_HEAD": r.Vertical_Head_Status = d; r.Vertical_Head_Remarks = remarks; r.Vertical_Head_ApprovedBy = by; r.Vertical_Head_Date = now; break;
                case "SENIOR_REVIEWER_1": r.SeniorReviewer1_Status = d; r.SeniorReviewer1_Remarks = remarks; r.SeniorReviewer1_ApprovedBy = by; r.SeniorReviewer1_Date = now; break;
                case "SENIOR_REVIEWER_2": r.SeniorReviewer2_Status = d; r.SeniorReviewer2_Remarks = remarks; r.SeniorReviewer2_ApprovedBy = by; r.SeniorReviewer2_Date = now; break;
                case "CEO": r.CEO_Status = d; r.CEO_Remarks = remarks; r.CEO_ApprovedBy = by; r.CEO_Date = now; break;
                case "FINANCE_CERTIFICATE": r.FinanceCertificate_Status = d; r.FinanceCertificate_Remarks = remarks; r.FinanceCertificate_ApprovedBy = by; r.FinanceCertificate_Date = now; break;
                case "AFFILIATIONS_VERIFY": r.AffiliationsVerify_Status = d; r.AffiliationsVerify_Remarks = remarks; r.AffiliationsVerify_ApprovedBy = by; r.AffiliationsVerify_Date = now; break;
                case "CERTIFICATE_ISSUANCE": r.CertificateIssuance_Status = d; r.CertificateIssuance_Remarks = remarks; r.CertificateIssuance_ApprovedBy = by; r.CertificateIssuance_Date = now; break;
            }
        }


        //private async Task GenerateInvoiceAsync(TPRegistration reg, string generatedBy)
        //{
        //    // Idempotent: never create a second invoice for the same registration
        //    if (reg.InvoiceId != null) return;
        //    if (await _context.Invoices.AnyAsync(x => x.TPRegistrationId == reg.Id))
        //        return;

        //    var amount = reg.MembershipFee ?? 0m;   // real fee, no GST for now

        //    var invoice = new Invoice
        //    {
        //        InvoiceNumber = await NextInvoiceNumberAsync(),
        //        TPRegistrationId = reg.Id,
        //        BaseAmount = amount,
        //        GstRate = 0m,
        //        GstAmount = 0m,
        //        TotalAmount = amount,
        //        PaymentTransactionId = reg.PayUTransactionId ?? reg.PaymentTransactionId,
        //        GeneratedOn = DateTime.UtcNow,
        //        GeneratedBy = generatedBy
        //    };

        //    _context.Invoices.Add(invoice);
        //    reg.Invoice = invoice;   // EF sets InvoiceId on save
        //}
        private async Task GenerateInvoiceAsync(TPRegistration reg, string generatedBy)
        {
            // Idempotent: never create a second invoice for the same registration
            if (reg.InvoiceId != null) return;
            if (await _context.Invoices.AnyAsync(x => x.TPRegistrationId == reg.Id))
                return;

            const decimal gstRate = 18m;
            var baseAmount = reg.MembershipFee ?? 0m;
            var gstAmount = Math.Round(baseAmount * gstRate / 100m, 2, MidpointRounding.AwayFromZero);

            var invoice = new Invoice
            {
                InvoiceNumber = await NextInvoiceNumberAsync(),
                TPRegistrationId = reg.Id,
                BaseAmount = baseAmount,
                GstRate = gstRate,
                GstAmount = gstAmount,
                TotalAmount = baseAmount + gstAmount,
                PaymentTransactionId = reg.PayUTransactionId ?? reg.PaymentTransactionId,
                GeneratedOn = DateTime.UtcNow,
                GeneratedBy = generatedBy
            };

            _context.Invoices.Add(invoice);
            reg.Invoice = invoice;   // EF sets InvoiceId on save
        }
        private async Task<string> NextInvoiceNumberAsync()
        {
            // Indian financial year: April to March, e.g. 2026-27
            var now = DateTime.UtcNow.AddHours(5.5);
            int startYear = now.Month >= 4 ? now.Year : now.Year - 1;
            var fy = $"{startYear}-{(startYear + 1) % 100:00}";
            var prefix = $"TSSC/{fy}/";

            var count = await _context.Invoices
                .CountAsync(x => x.InvoiceNumber.StartsWith(prefix));

            return $"{prefix}{count + 1:0000}";   // TSSC/2026-27/0001
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize]
        public async Task<IActionResult> BulkDownload(List<int> selectedIds)
        {
            if (selectedIds == null || selectedIds.Count == 0)
                return BadRequest("Please select at least one registration.");

            selectedIds = selectedIds
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (selectedIds.Count == 0 || selectedIds.Count > 100)
                return BadRequest("Select between 1 and 100 registrations.");


            var registrations = await _context.TPRegistrations
    .Where(r => selectedIds.Contains(r.Id))
    .ToDictionaryAsync(r => r.Id);
            if (registrations.Count != selectedIds.Count)
                return BadRequest("One or more registrations are invalid.");


            // Create Excel workbook
            using var workbook = new XLWorkbook();

            var worksheet = workbook.Worksheets.Add("Registrations");

            string[] baseHeaders =
{
    "Registration ID",
    "Organization Name",
    "Organization Type",
    "Registration Number",
    "Applicant / Signatory",
    "Designation",
    "Email",
    "Mobile Number",
    "Submitted On",
    "Status",
    "Overall Approval Status",
    "Current Stage",

    "PayU Transaction ID",
    "PayU Reference ID",
    "PayU Status"
};

            var approvalStages = new[]
{
    "Affiliations (Assign)",
    "Regional Head",
    "Finance Head",
    "Vertical Head",
    "Senior Reviewer 1",
    "Senior Reviewer 2",
    "CEO",
    "Payment by TP",
    "Finance (Payment Confirmation)",
    "Affiliations (Verify)",
    "Certificate Issuance"
};

            // Base headers
            int col = 1;

            foreach (var header in baseHeaders)
            {
                worksheet.Cell(1, col++).Value = header;
            }

            // Four columns for each approval stage
            foreach (var stage in approvalStages)
            {
                worksheet.Cell(1, col++).Value = $"{stage} Status";
                worksheet.Cell(1, col++).Value = $"{stage} Date";
                worksheet.Cell(1, col++).Value = $"{stage} Remarks";
                worksheet.Cell(1, col++).Value = $"{stage} Approved By";
            }

            // Populate rows

            // Populate rows
            int row = 2;

            foreach (var registration in registrations.Values
                         .OrderBy(r => r.OrganizationName))
            {
                // Always start data from column 1
                int dataCol = 1;

                // BASE DETAILS
                worksheet.Cell(row, dataCol++).Value = registration.Id;
                worksheet.Cell(row, dataCol++).Value = registration.OrganizationName ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.OrganizationType ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.RegistrationNumber ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.AuthorizedSignatoryName ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.Designation ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.Email ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.MobileNumber ?? "";

                if (registration.CreatedOn != default)
                {
                    worksheet.Cell(row, dataCol).Value = registration.CreatedOn;
                    worksheet.Cell(row, dataCol).Style.DateFormat.Format = "dd MMM yyyy";
                }
                dataCol++;

                worksheet.Cell(row, dataCol++).Value = registration.Status ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.OverallApprovalStatus ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.CurrentStage ?? "";

                // PAYU DETAILS
                worksheet.Cell(row, dataCol++).Value = registration.PayUTransactionId ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.PayUReferenceId ?? "";
                worksheet.Cell(row, dataCol++).Value = registration.PayUStatus ?? "";

                // APPROVAL DETAILS - 11 STAGES
                var approvals = new (string? Status, DateTime? Date,
                                     string? Remarks, string? ApprovedBy)[]
                {
        // 1. Affiliations (Assign)
        (
            registration.Affiliations_Status,
            registration.Affiliations_Date,
            registration.Affiliations_Remarks,
            registration.Affiliations_ApprovedBy
        ),

        // 2. Regional Head
        (
            registration.Regional_Head_Status,
            registration.Regional_Head_Date,
            registration.Regional_Head_Remarks,
            registration.Regional_Head_ApprovedBy
        ),

        // 3. Finance Head
        (
            registration.Finance_Status,
            registration.Finance_Date,
            registration.Finance_Remarks,
            registration.Finance_ApprovedBy
        ),

        // 4. Vertical Head
        (
            registration.Vertical_Head_Status,
            registration.Vertical_Head_Date,
            registration.Vertical_Head_Remarks,
            registration.Vertical_Head_ApprovedBy
        ),

        // 5. Senior Reviewer 1
        (
            registration.SeniorReviewer1_Status,
            registration.SeniorReviewer1_Date,
            registration.SeniorReviewer1_Remarks,
            registration.SeniorReviewer1_ApprovedBy
        ),

        // 6. Senior Reviewer 2
        (
            registration.SeniorReviewer2_Status,
            registration.SeniorReviewer2_Date,
            registration.SeniorReviewer2_Remarks,
            registration.SeniorReviewer2_ApprovedBy
        ),

        // 7. CEO
        (
            registration.CEO_Status,
            registration.CEO_Date,
            registration.CEO_Remarks,
            registration.CEO_ApprovedBy
        ),

        // 8. Payment by TP
        (
            registration.PaymentProcess_Status,
            registration.PaymentProcess_Date,
            registration.PaymentProcess_Remarks,
            registration.PaymentProcess_ApprovedBy
        ),

        // 9. Finance (Payment Confirmation)
        (
            registration.FinanceCertificate_Status,
            registration.FinanceCertificate_Date,
            registration.FinanceCertificate_Remarks,
            registration.FinanceCertificate_ApprovedBy
        ),

        // 10. Affiliations (Verify)
        (
            registration.AffiliationsVerify_Status,
            registration.AffiliationsVerify_Date,
            registration.AffiliationsVerify_Remarks,
            registration.AffiliationsVerify_ApprovedBy
        ),

        // 11. Certificate Issuance
        (
            registration.CertificateIssuance_Status,
            registration.CertificateIssuance_Date,
            registration.CertificateIssuance_Remarks,
            registration.CertificateIssuance_ApprovedBy
        )
                };

                foreach (var approval in approvals)
                {
                    worksheet.Cell(row, dataCol++).Value = approval.Status ?? "";

                    if (approval.Date.HasValue)
                    {
                        worksheet.Cell(row, dataCol).Value = approval.Date.Value;
                        worksheet.Cell(row, dataCol).Style.DateFormat.Format = "dd MMM yyyy";
                    }
                    dataCol++;

                    worksheet.Cell(row, dataCol++).Value = approval.Remarks ?? "";
                    worksheet.Cell(row, dataCol++).Value = approval.ApprovedBy ?? "";
                }

                row++;
            }


            // Format the Excel sheet
            // FORMAT EXCEL - ADD THIS HERE
            int lastColumn = baseHeaders.Length + (approvalStages.Length * 4);

            var headerRange = worksheet.Range(1, 1, 1, lastColumn);

            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightBlue;
            headerRange.Style.Alignment.WrapText = true;

            worksheet.SheetView.FreezeRows(1);

            worksheet.Range(1, 1, row - 1, lastColumn).SetAutoFilter();

            worksheet.Columns().AdjustToContents(1, 30);

            foreach (var column in worksheet.Columns())
            {
                if (column.Width > 35)
                    column.Width = 35;
            }

            // SAVE WORKBOOK
            using var excelStream = new MemoryStream();
            workbook.SaveAs(excelStream);
            excelStream.Position = 0;
            // 3. Get document metadata for the selected registrations.
            var documents = await _context.TPRegistrationDocuments
                .Where(d => selectedIds.Contains(d.TPRegistrationId))
                .OrderBy(d => d.TPRegistrationId)
                .ThenBy(d => d.DocumentType)
                .ToListAsync();

            if (string.IsNullOrWhiteSpace(_environment.WebRootPath))
                return StatusCode(500, "The web root directory is not configured.");

            // Assumed storage:
            // wwwroot/uploads/tp-registrations/{RegistrationId}/{FileName}
            var uploadRoot = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "tp-registrations");

            using var zipStream = new MemoryStream();

            using (var archive = new ZipArchive(
                zipStream,
                ZipArchiveMode.Create,
                leaveOpen: true))
            {
                // 4. Add the Excel registration list to the ZIP.
                var excelEntry = archive.CreateEntry(
                    "TP_Registrations.xlsx",
                    CompressionLevel.Optimal);

                using (var entryStream = excelEntry.Open())
                {
                    excelStream.CopyTo(entryStream);
                }

                // 5. Add each selected registration's documents.
                int addedFiles = 0;

                foreach (var document in documents)
                {
                    if (!registrations.TryGetValue(
                            document.TPRegistrationId,
                            out var registration))
                    {
                        continue;
                    }

                    var fileName = Path.GetFileName(
                        document.FileName ?? "");

                    if (string.IsNullOrWhiteSpace(fileName))
                        continue;

                    var registrationFolder = Path.GetFullPath(
                        Path.Combine(
                            uploadRoot,
                            document.TPRegistrationId.ToString()));

                    var fullPath = Path.GetFullPath(
                        Path.Combine(registrationFolder, fileName));

                    var expectedPrefix = registrationFolder
                        .TrimEnd(Path.DirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;

                    if (!fullPath.StartsWith(
                            expectedPrefix,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!System.IO.File.Exists(fullPath))
                        continue;

                    // Organization name as the folder name.
                    var organizationName = string.IsNullOrWhiteSpace(
                        registration.OrganizationName)
                            ? $"Registration_{document.TPRegistrationId}"
                            : registration.OrganizationName.Trim();

                    foreach (var invalidChar in Path.GetInvalidFileNameChars())
                    {
                        organizationName =
                            organizationName.Replace(invalidChar, '_');
                    }

                    // Friendly document-type prefix + original filename.
                    var documentType = string.IsNullOrWhiteSpace(
                        document.DocumentType)
                            ? "Document"
                            : document.DocumentType.Trim();

                    foreach (var invalidChar in Path.GetInvalidFileNameChars())
                    {
                        documentType = documentType.Replace(invalidChar, '_');
                    }

                    documentType = string.Join(
                        "_",
                        documentType.Split(
                            new[] { ' ', '-', '_' },
                            StringSplitOptions.RemoveEmptyEntries));

                    var extension = Path.GetExtension(fileName);

                    var originalFileName =
                        Path.GetFileNameWithoutExtension(fileName);

                    var renamedFile =
                        $"{documentType}_{originalFileName}{extension}";

                    var entryName =
                        $"{organizationName}/{renamedFile}";

                    archive.CreateEntryFromFile(
                        fullPath,
                        entryName,
                        CompressionLevel.Optimal);

                    addedFiles++;
                }
            }

            // The Excel file is still useful even if some or all
            // selected registrations have no accessible physical documents.
            zipStream.Position = 0;

            return File(
                zipStream.ToArray(),
                "application/zip",
                $"TPRegistrations_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
        }

        [Authorize, HttpGet]
        public async Task<IActionResult> DownloadInvoice(int id)
        {

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();
            var roles = await _userManager.GetRolesAsync(user);
            bool allowed =
                roles.Contains("AffiliationTeam")
                || roles.Contains("Finance")
                || await _context.TPWorkflowApprovers.AnyAsync(a =>
                       a.IsActive && a.ApproverType == "User" && a.ApplicationUserId == user.Id
                       && (a.StageCode == "FINANCE" || a.StageCode == "FINANCE_CERTIFICATE"));

            if (!allowed) return NotFound();


            // Staff only: must have an Employee record
            var isStaff = await _context.Employee
                .AnyAsync(e => e.ApplicationUserId == user.Id);
            if (!isStaff) return NotFound();

            var reg = await _context.TPRegistrations
                .AsNoTracking()
                .Include(x => x.Invoice)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (reg?.Invoice == null) return NotFound();

            var logo = Path.Combine(_environment.WebRootPath, "assets/images", "logo.png"); // your real logo path; skipped if missing
            var bytes = InvoicePdfBuilder.Build(reg.Invoice, reg, logo);

            var fileName = $"Invoice-{reg.Invoice.InvoiceNumber.Replace('/', '-')}.pdf";
            return File(bytes, "application/pdf", fileName);
        }


    }
}
