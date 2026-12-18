namespace TSSC.Unified.Services
{
    using Microsoft.AspNetCore.Identity;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Caching.Memory;
    using QUIZAPP;
    using QUIZAPP.Models;
    using TSSC.Unified.Areas.HRMS.Controllers;

    //public record MenuUser(
    //    int EmployeeId,
    //    bool IsHR,
    //    bool IsManager,
    //    bool IsFinanceEmployee,
    //    bool IsFinanceHead,
    //    bool IsCEO);
    public record MenuUser(
    int EmployeeId,
    bool IsHR,
    bool IsManager,
    bool IsFinanceEmployee,
    bool IsFinanceHead,
    bool IsCEO,
    string? ApplicationUserId);
    public record MenuCounts(
    int AllRegularizations,
    int AllODRequests,
    int HRLeaveRequests,
    int ManageLeaves,
    int Tasks,
    int PendingApprovals,
    int ReimbursementRequests,
    int ManagerRegularizations,
    int ManagerODRequests, int tpPendingApprovals, int NewRegistrations, int ManagerResultRequests, int ManagerBatchApprovals,
    int DomainPendingResults,
int PlatformPendingResults)
    {
        public static readonly MenuCounts Empty = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0,0,0,0,0,0);

        // HR > Attendance Management (parent dot)
        public int AttendanceTotal => AllRegularizations + AllODRequests;

        // Team > Attendance Approvals (parent dot, non-HR managers)
        public int ApprovalsAttendanceTotal => ManagerRegularizations + ManagerODRequests;
    }

    public interface IMenuCountService
    {
        Task<MenuCounts> GetAsync(MenuUser u);
        void Invalidate(int employeeId);
    }

    public class MenuCountService : IMenuCountService
    {
        private readonly AppdbContext _db;
        private readonly IMemoryCache _cache;
        UserManager<AppUser> _userManager;

        public MenuCountService(AppdbContext db, IMemoryCache cache, UserManager<AppUser> userManager)
        {
            _db = db;
            _cache = cache;
            _userManager = userManager;
        }

        private static string Key(int id) => $"menucounts:{id}";

        public void Invalidate(int employeeId) => _cache.Remove(Key(employeeId));

        public Task<MenuCounts> GetAsync(MenuUser u) =>
        _cache.GetOrCreateAsync(Key(u.EmployeeId), async entry =>
    {
        entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
        var id = u.EmployeeId;

        // ---------- Leave / Regularization / OD ----------
        var allLeaves = _db.LeaveRequest.AsNoTracking().Where(x => x.Status == "Pending");
        var allRegs = _db.AttendanceRegularization.AsNoTracking().Where(x => x.Status == "Pending");
        var allOds = _db.ODRequest.AsNoTracking().Where(x => x.Status == "Pending");

        // HR scope: everyone
        int hrLeaveCount = u.IsHR ? await allLeaves.CountAsync() : 0;
        int hrRegCount = u.IsHR ? await allRegs.CountAsync() : 0;
        int hrOdCount = u.IsHR ? await allOds.CountAsync() : 0;

        // Manager scope: direct reportees only
        int teamLeaveCount = 0, teamRegCount = 0, teamOdCount = 0;
        if (u.IsManager)
        {
            var reportees = _db.Employee
                .Where(x => x.ReportingManagerId == id)
                .Select(x => x.EmployeeId);

            teamLeaveCount = await allLeaves.Where(x => reportees.Contains(x.EmployeeId)).CountAsync();
            teamRegCount = await allRegs.Where(x => reportees.Contains(x.EmployeeId)).CountAsync();
            teamOdCount = await allOds.Where(x => reportees.Contains(x.EmployeeId)).CountAsync();
        }

        // ---------- Tasks ----------
        int taskCount = await GetTaskCountAsync(u);

        int newRegistrationCount = await _db.TrainerRegistration
    .AsNoTracking()
    .CountAsync(x =>
        x.RegistrationType == "New" &&
        x.EmployeeApprovalStatus == "Pending" &&
        x.IsActive);

        int managerResultRequests = await _db.ScreeningSchedule
      .AsNoTracking()
      .CountAsync(s =>
          s.ResultRequested == true &&
          s.Status == "Scheduled" && s.Status != "Success" && s.Status != "Rejected"
      );
        
        
        int managerBatchApprovals = await _db.BatchMaster
            .AsNoTracking()
            .CountAsync(x =>
                x.VerticalHeadApprovedBy == null
            );

        // Get logged-in Assessment Agency
       

        var agency = await _db.AssessmentAgency
     .AsNoTracking()
     .FirstOrDefaultAsync(x =>
         x.UserId == u.EmployeeId.ToString() &&
         x.IsActive);

        int domainPendingResults = 0;
        int platformPendingResults = 0;

        if (agency != null)
        {
            domainPendingResults = await _db.BatchMaster
                .AsNoTracking()
                .CountAsync(x =>
                    x.AgencyApprovalStatus == "Approved" &&
                    x.AgencySent &&
                    x.DomainAssessmentAgencyId == agency.Id &&
                    x.DomainResultUploaded == false);

            platformPendingResults = await _db.BatchMaster
                .AsNoTracking()
                .CountAsync(x =>
                    x.AgencyApprovalStatus == "Approved" &&
                    x.AgencySent &&
                    x.PlatformAssessmentAgencyId == agency.Id &&
                    x.PlatformResultUploaded == false);
        }
        // ---------- Internal Approvals: Pending Approvals ----------
        int approvals = await _db.Reimbursements.AsNoTracking()
            .Where(x => x.IsActive)
            .CountAsync(x =>
                (x.Approver2Id == id && x.Approver2Status == "Pending") ||
                (x.Approver3Id == id && x.Approver2Status == "Approved" && x.Approver3Status == "Pending") ||
                (x.Approver4Id == id && x.Approver2Status == "Approved" && x.Approver3Status == "Approved" && x.Approver4Status == "Pending") ||
                (x.Approver5Id == id && x.Approver2Status == "Approved" && x.Approver3Status == "Approved" && x.Approver4Status == "Approved" && x.Approver5Status == "Pending") ||
                (x.Approver6Id == id && x.Approver2Status == "Approved" && x.Approver3Status == "Approved" && x.Approver4Status == "Approved" && x.Approver5Status == "Approved" && x.Approver6Status == "Pending"));

        // ---------- Reimbursement Requests (one stage per user, same priority as menu) ----------
        int reimb = await GetReimbursementCountAsync(u);
        int tpPendingApprovals = await GetTPPendingApprovalCountAsync(u);
        return new MenuCounts(
            hrRegCount,        // 1 HR > All Regularizations
            hrOdCount,         // 2 HR > All OD Requests
            hrLeaveCount,      // 3 HR > Leave Requests
            teamLeaveCount,    // 4 Team > Manage Leave Requests
            taskCount, approvals, reimb,
            teamRegCount,      // 8 Team > Regularization Requests (manager)
            teamOdCount, tpPendingApprovals, newRegistrationCount, managerResultRequests, managerBatchApprovals,
            domainPendingResults, platformPendingResults);      // 9 Team > OD Requests (manager)
    })!;
        
        private async Task<int> GetTaskCountAsync(MenuUser u)
        {
            return await _db.Tasks
            .AsNoTracking()
            .CountAsync(t =>
                t.AssignedTo == u.EmployeeId &&
                t.IsActive &&
                t.Status == "Pending");
        }
        private async Task<int> GetReimbursementCountAsync(MenuUser u)
        {
            var claims = _db.Reimbursement.AsNoTracking();   // REIMBURSEMENT

            if (u.IsManager)
                return await claims.CountAsync(x =>
                    x.Status == "Pending Manager Approval" &&
                    _db.Employee.Any(e => e.EmployeeId == x.EmployeeId && e.ReportingManagerId == u.EmployeeId));

            if (u.IsFinanceEmployee)
                return await claims.CountAsync(x =>
                    x.IsActive &&
                    x.Status == "Manager Approved" &&
                    x.FinanceStatus == "Pending");
            if (u.IsHR) return await claims.CountAsync(x => x.FinanceStatus == "Finance Approved" && x.HRStatus == "Pending");
            
            if (u.IsFinanceHead) return await claims.CountAsync(x => x.FinanceStatus == "Finance Approved" &&
                    x.HRStatus == "HR Approved" && x.FinanceHeadStatus == "Pending");
           
            if (u.IsCEO) return await claims.CountAsync(x => x.FinanceStatus == "Finance Approved" &&
                    x.HRStatus == "HR Approved" &&
                    x.FinanceHeadStatus == "Finance Head Approved" && x.CEOStatus == "Pending");
            return 0;
        }
        private async Task<int> GetTPPendingApprovalCountAsync(MenuUser u)
        {
            if (string.IsNullOrWhiteSpace(u.ApplicationUserId))
                return 0;

            var appUser = await _userManager.FindByIdAsync(u.ApplicationUserId);
            if (appUser == null)
                return 0;

            var userId = appUser.Id;
            var roleNames = (await _userManager.GetRolesAsync(appUser)).ToList();

            // Stages this user is an approver for (System stages like payment never count)
            var assignedStages = await _db.TPWorkflowApprovers
                .AsNoTracking()
                .Where(a => a.IsActive &&
                            a.ApproverType != "System" &&
                            (
                                (a.ApproverType == "Role" &&
                                 a.RoleName != null &&
                                 roleNames.Contains(a.RoleName))
                                ||
                                (a.ApproverType == "User" &&
                                 a.ApplicationUserId == userId)
                            ))
                .Select(a => a.StageCode)
                .Distinct()
                .ToListAsync();

            // Regional is granted by assignment, not by role
            var regionalAssigned = await _db.TPRegistrations.AsNoTracking()
                .AnyAsync(r => r.AssignedRegionalUserId == userId);

            var otherStages = assignedStages.Where(s => s != "REGIONAL").ToList();
            bool countRegional = regionalAssigned || assignedStages.Contains("REGIONAL");

            if (otherStages.Count == 0 && !countRegional)
                return 0;

            var open = _db.TPRegistrations.AsNoTracking()
                .Where(r => r.OverallApprovalStatus != "Approved" &&
                            r.OverallApprovalStatus != "Rejected");

            int count = 0;

            if (otherStages.Contains("AFFILIATIONS_ASSIGN"))
                count += await open.CountAsync(r => r.CurrentStage == "AFFILIATIONS_ASSIGN" &&
                    (r.Affiliations_Status == null || r.Affiliations_Status == "Pending"));

            if (countRegional)
                count += await open.CountAsync(r => r.CurrentStage == "REGIONAL" &&
                    r.AssignedRegionalUserId == userId &&
                    (r.Regional_Head_Status == null || r.Regional_Head_Status == "Pending"));

            if (otherStages.Contains("FINANCE"))
                count += await open.CountAsync(r => r.CurrentStage == "FINANCE" &&
                    (r.Finance_Status == null || r.Finance_Status == "Pending"));

            if (otherStages.Contains("VERTICAL_HEAD"))
                count += await open.CountAsync(r => r.CurrentStage == "VERTICAL_HEAD" &&
                    (r.Vertical_Head_Status == null || r.Vertical_Head_Status == "Pending"));

            if (otherStages.Contains("SENIOR_REVIEWER_1"))
                count += await open.CountAsync(r => r.CurrentStage == "SENIOR_REVIEWER_1" &&
                    (r.SeniorReviewer1_Status == null || r.SeniorReviewer1_Status == "Pending"));

            if (otherStages.Contains("SENIOR_REVIEWER_2"))
                count += await open.CountAsync(r => r.CurrentStage == "SENIOR_REVIEWER_2" &&
                    (r.SeniorReviewer2_Status == null || r.SeniorReviewer2_Status == "Pending"));

            if (otherStages.Contains("CEO"))
                count += await open.CountAsync(r => r.CurrentStage == "CEO" &&
                    (r.CEO_Status == null || r.CEO_Status == "Pending"));

            if (otherStages.Contains("FINANCE_CERTIFICATE"))
                count += await open.CountAsync(r => r.CurrentStage == "FINANCE_CERTIFICATE" &&
                    (r.FinanceCertificate_Status == null || r.FinanceCertificate_Status == "Pending"));

            if (otherStages.Contains("AFFILIATIONS_VERIFY"))
                count += await open.CountAsync(r => r.CurrentStage == "AFFILIATIONS_VERIFY" &&
                    (r.AffiliationsVerify_Status == null || r.AffiliationsVerify_Status == "Pending"));

            return count;
        }
    }
}
