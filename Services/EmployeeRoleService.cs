using Microsoft.AspNetCore.Identity;
using QUIZAPP;
using QUIZAPP.Models;

namespace TSSC.Unified.Services
{
    public static class EmployeeRoles
    {
        public const string Base = "Employee";

        // Allowed list: a role not listed here is never offered to, added to or removed from an employee.
        public static readonly string[] Assignable =
        {
            "AffiliationTeam", "AssessmentTeam", "BusinessHead", "CEO", "CertificationTeam",
            "COETeam", "CSRTeam", "Employee", "Finance", "FinanceTeam", "GrievanceTeam", "HR",
            "ITAdmin", "Letter", "MonitoringTeam", "PaidProgramsTeam", "PaidTrainingOps",
            "ProjectManager", "RegionalHead", "RegionalOffice", "StandardsTeam", "TOTTOAADMIN",
            "ValidationTeam", "VerticalHead"
        };

        public static bool IsAssignable(string role) =>
            Assignable.Contains(role, StringComparer.OrdinalIgnoreCase);

        // Cleans posted values and always includes the base Employee role.
        public static List<string> Normalize(IEnumerable<string>? posted) =>
            (posted ?? Enumerable.Empty<string>())
                .Append(Base)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
    }

    public interface IEmployeeRoleService
    {
        Task<IdentityResult> UpdateAsync(AppUser user, IEnumerable<string>? selected);
    }

    public class EmployeeRoleService : IEmployeeRoleService
    {
        private readonly AppdbContext _db;
        private readonly UserManager<AppUser> _userManager;

        public EmployeeRoleService(AppdbContext db, UserManager<AppUser> userManager)
        {
            _db = db;
            _userManager = userManager;
        }

        public async Task<IdentityResult> UpdateAsync(AppUser user, IEnumerable<string>? selected)
        {
            var wanted = EmployeeRoles.Normalize(selected);

            if (wanted.Any(r => !EmployeeRoles.IsAssignable(r)))
                return Fail("One or more selected roles cannot be assigned to an employee.");

            var current = await _userManager.GetRolesAsync(user);

            if (current.Contains("Admin"))
                return Fail("Roles of the Admin account cannot be changed here.");

            var add = wanted.Except(current, StringComparer.OrdinalIgnoreCase).ToList();

            // Only remove roles this screen manages. Any other role stays.
            var remove = current
                .Where(r => EmployeeRoles.IsAssignable(r) &&
                            !wanted.Contains(r, StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (add.Count == 0 && remove.Count == 0)
                return IdentityResult.Success;

            await using var transaction = await _db.Database.BeginTransactionAsync();

            if (add.Count > 0)
            {
                var added = await _userManager.AddToRolesAsync(user, add);
                if (!added.Succeeded) return added;   // rolls back on dispose
            }

            if (remove.Count > 0)
            {
                var removed = await _userManager.RemoveFromRolesAsync(user, remove);
                if (!removed.Succeeded) return removed;
            }

            // Forces the user's cookie to be re-checked, so old access does not linger.
            var stamp = await _userManager.UpdateSecurityStampAsync(user);
            if (!stamp.Succeeded) return stamp;

            await transaction.CommitAsync();
            return IdentityResult.Success;
        }

        private static IdentityResult Fail(string message) =>
            IdentityResult.Failed(new IdentityError { Code = "EmployeeRole", Description = message });
    }
}
