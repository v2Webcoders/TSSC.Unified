using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using QUIZAPP;
using AspNetCore.ReportingServices.ReportProcessing.ReportObjectModel;

namespace TSSC.Unified.Helpers
{
    public class ProjectHelper
    {
        private  readonly AppdbContext _context;
        private  readonly IHttpContextAccessor _httpContextAccessor;

        public   ProjectHelper(
            AppdbContext context,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        


        public sealed record ProjectAccess(int ProjectId, string TemplateType, int Target, DateTime StartDate, DateTime EndDate);

        public  async Task<ProjectAccess?> GetProjectAccessAsync(int projectId)
        {
            var httpContext = new HttpContextAccessor().HttpContext;
            var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var a = await _context.ProjectAllocation.AsNoTracking()
                .Where(x => x.IsActive && x.ProjectId == projectId && x.Tp.ApplicationUserId == userId
                         && x.Project.IsActive && x.Project.ProjectApprovalStatus == "Approved")
                .Select(x => new { x.ProjectId, x.Project.ProjectTypeId, x.Target, x.StartDate, x.EndDate })
                .FirstOrDefaultAsync();
            if (a == null) return null;

            //var type = a.ProjectTypeId switch { 1 => "CSR", 2 => "Paid", _ => null };   // Government batches are not created by TPs
            var type = a.ProjectTypeId == 1 ? "CSR" : null;
            return type == null ? null : new ProjectAccess(a.ProjectId, type, a.Target, a.StartDate, a.EndDate);
        }
    }
}