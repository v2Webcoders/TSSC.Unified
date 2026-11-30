using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Globalization;

namespace TSSC.Unified.Services
{
    public class StandardsHeadApprovalService
    {
        private const string RoleName = "StandardsHead";   // ASSUMED: must match AspNetRoles.Name exactly
        private const string StageName = "StandardsHead";  // ASSUMED: value stored in CurrentStage columns

        private readonly AppdbContext _context;

        public StandardsHeadApprovalService(AppdbContext context)
        {
            _context = context;
        }

        // Null when the logged-in user is not an active Standards Head employee.
        public async Task<int?> GetStandardsHeadEmployeeIdAsync(string userId)
        {
            return await (
                from e in _context.Employee
                join d in _context.Designation on e.DesignationId equals d.DesignationId
                where e.ApplicationUserId == userId
                      && e.IsActive
                      && d.DesignationName.Trim() == "GM - Head Standards & Technology"
                select (int?)e.EmployeeId
            ).FirstOrDefaultAsync();
        }

        public async Task<ApprovalHeader?> GetHeaderAsync(string source, long id, int shId)
        {
            var approval = await _context.StandardsHeadApprovals
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.SourceTable == source &&
                x.ApprovalId == id &&
                x.ApproverEmployeeId == shId);

            if (approval == null)
                return null;

            return new ApprovalHeader
            {
                ApprovalId = approval.ApprovalId,
                RequestId = approval.RequestId,
                RequestType = approval.RequestType,
                RequestTitle = approval.RequestTitle,
                Department = approval.Department,
                SubmittedBy = approval.SubmittedBy,
                SubmittedDate = approval.SubmittedDate,
                DueDate = approval.DueDate,
                Priority = approval.Priority,
                Status = approval.Status,
                CurrentStage = approval.CurrentStage ?? "",
                SourceTable = approval.SourceTable,
                ApprovalStep = approval.ApprovalStep
            };
        }

        public async Task<ApprovalDetailsVm> GetDetailsAsync(ApprovalHeader h, int shId)
        {
            var vm = new ApprovalDetailsVm { Header = h };

            switch (h.SourceTable)
            {
                case "LeaveRequest":
                    {
                        var leave = await _context.LeaveRequest
                            .AsNoTracking()
                            .FirstOrDefaultAsync(x => x.LeaveRequestId == h.ApprovalId);

                        if (leave == null)
                            break;

                        var leaveTypeName = await _context.LeaveType
                            .Where(x => x.LeaveTypeId == leave.LeaveTypeId)
                            .Select(x => x.LeaveTypeName)
                            .FirstOrDefaultAsync();

                        vm.Details.Add(new("Leave Type", leaveTypeName ?? "-"));
                        vm.Details.Add(new("From Date", leave.FromDate.ToString("dd MMM yyyy")));
                        vm.Details.Add(new("To Date", leave.ToDate.ToString("dd MMM yyyy")));
                        vm.Details.Add(new("Total Days", leave.TotalDays.ToString()));
                        vm.Details.Add(new("Reason", leave.Reason ?? "-"));

                        vm.Trail.Add(new("Standards Head", leave.Status ?? "Pending", true));
                        break;
                    }

                case "Reimbursements":
                    {
                        var r = await _context.Reimbursements
                            .AsNoTracking()
                            .FirstOrDefaultAsync(x => x.ReimbursementId == h.ApprovalId);

                        if (r == null)
                            break;

                        vm.Details.Add(new("Category", r.ExpenseCategory ?? "-"));
                        vm.Details.Add(new("Amount",
                            "₹" + Convert.ToDecimal(r.ExpenseAmount)
                                .ToString("N0", new CultureInfo("en-IN"))));

                        var approvers = new[]
                        {
                    (r.Approver1Id, r.Approver1Status),
                    (r.Approver2Id, r.Approver2Status),
                    (r.Approver3Id, r.Approver3Status),
                    (r.Approver4Id, r.Approver4Status),
                    (r.Approver5Id, r.Approver5Status),
                    (r.Approver6Id, r.Approver6Status)
                };

                        for (int i = 0; i < approvers.Length; i++)
                        {
                            if (approvers[i].Item1 == null)
                                continue;

                            vm.Trail.Add(new(
                                $"Approver {i + 1}",
                                approvers[i].Item2 ?? "Pending",
                                Convert.ToInt32(approvers[i].Item1) == shId));
                        }
                        break;
                    }
            }

            return vm;
        }

        public async Task<(bool Ok, string Message)> DecideAsync(DecideApprovalInput input, int shId)
        {
            var remarks = input.Remarks?.Trim();

            if (input.Decision != ApprovalDecision.Approved && string.IsNullOrWhiteSpace(remarks))
                return (false, "Remarks are required to reject or return a request.");

            var h = await GetHeaderAsync(input.Source, input.Id, shId);
            if (h == null)
                return (false, "This request is no longer waiting for your decision.");

            var status = input.Decision.ToString();

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var rows = 0;

                switch (h.SourceTable)
                {
                    case "LeaveRequest":
                        {
                            var leave = await _context.LeaveRequest.FirstOrDefaultAsync(x =>
                                x.LeaveRequestId == h.ApprovalId &&
                                x.ApproverId == shId &&
                                x.Status == "Pending");

                            if (leave != null)
                            {
                                leave.Status = status;
                                leave.ApprovedDate = DateTime.Now;
                                leave.ApprovalRemarks = remarks;
                                rows = 1;
                            }
                            break;
                        }

                    case "Reimbursements":
                        rows = await DecideReimbursementAsync(h, shId, status);
                        break;
                }

                if (rows == 0)
                {
                    await tx.RollbackAsync();
                    return (false, "This request was already decided or is no longer waiting for you.");
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return (true, $"{h.RequestId} marked as {status.ToLowerInvariant()}.");
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        private async Task<int> DecideReimbursementAsync(ApprovalHeader h, int shId, string status)
        {
            var n = h.ApprovalStep ?? 0;
            if (n < 1 || n > 6) return 0;

            var r = await _context.Reimbursements.FirstOrDefaultAsync(x =>
                x.ReimbursementId == h.ApprovalId && x.IsActive && x.FinalStatus == "Pending");
            if (r == null) return 0;

            var ids = new[] { r.Approver1Id, r.Approver2Id, r.Approver3Id, r.Approver4Id, r.Approver5Id, r.Approver6Id };
            var statuses = new[] { r.Approver1Status, r.Approver2Status, r.Approver3Status, r.Approver4Status, r.Approver5Status, r.Approver6Status };

            if (ids[n - 1] != shId) return 0;
            if (!string.IsNullOrEmpty(statuses[n - 1]) && statuses[n - 1] != "Pending") return 0;

            switch (n)
            {
                case 1: r.Approver1Status = status; break;
                case 2: r.Approver2Status = status; break;
                case 3: r.Approver3Status = status; break;
                case 4: r.Approver4Status = status; break;
                case 5: r.Approver5Status = status; break;
                case 6: r.Approver6Status = status; break;
            }

            if (status == "Approved")
            {
                var allApproved = true;
                for (int i = 0; i < 6; i++)
                {
                    if (ids[i] != null && statuses[i] != "Approved" && i != n - 1)
                    {
                        allApproved = false;
                        break;
                    }
                }
                if (allApproved) r.FinalStatus = "Approved";
            }
            else
            {
                r.FinalStatus = status;
            }

            return 1;
        }
    }
}