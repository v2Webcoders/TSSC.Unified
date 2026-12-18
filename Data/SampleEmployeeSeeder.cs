
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using TSSC.Unified.Models;

namespace TSSC.Unified.Data
{
    public class SampleEmployeeSeeder
    {
        private readonly AppdbContext _context;
        private readonly UserManager<AppUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        private const string Password = "Temp@12345";

        public SampleEmployeeSeeder(
            AppdbContext context,
            UserManager<AppUser> userManager,
            RoleManager<IdentityRole> roleManager)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
        }

        private record SampleEmployee(
            string Role,
            string Name,
            int DepartmentId,
            int DesignationId);








        public async Task SeedAsync()
        {
            var employees = new List<SampleEmployee>
    {
        new("CEO", "Lt Gen Kulbhushan S", 22, 46),
        new("Finance", "Surender Singh", 25, 50)
    };

            // Validate Identity roles
            foreach (var item in employees)
            {
                if (!await _roleManager.RoleExistsAsync(item.Role))
                    throw new Exception(
                        $"Identity role '{item.Role}' does not exist.");
            }

            // Validate departments
            foreach (var id in employees.Select(x => x.DepartmentId).Distinct())
            {
                if (!await _context.Department.AnyAsync(
                    x => x.DepartmentId == id))
                    throw new Exception($"Department ID {id} not found.");
            }

            // Validate designations
            foreach (var id in employees.Select(x => x.DesignationId).Distinct())
            {
                if (!await _context.Designation.AnyAsync(
                    x => x.DesignationId == id))
                    throw new Exception($"Designation ID {id} not found.");
            }

            // Create CEO first
            var ceoData = employees.Single(x => x.Role == "CEO");

            var ceo = await CreateEmployee(
                ceoData,
                10,
                null);

            // Create Surender reporting to CEO
            var surenderData = employees.Single(
                x => x.Name == "Surender Singh");

            var surender = await CreateEmployee(
                surenderData,
                9,
                ceo.EmployeeId);

            Console.WriteLine(
                $"CEO: {ceo.EmployeeId} - {ceo.FirstName} {ceo.LastName}");

            Console.WriteLine(
                $"Vertical Head: {surender.EmployeeId} - {surender.FirstName} {surender.LastName}");
        }




        private async Task<Employee> CreateEmployee(
            SampleEmployee item,
            int sequence,
            int? reportingManagerId)
        {
            // Unique email for every employee
            string email =
                $"subodh+{item.Name.ToLowerInvariant().Replace(" ", ".")}@v2web.in";

            string employeeCode = $"ROLE{sequence:000}";

            var user = await _userManager.FindByEmailAsync(email);

            if (user == null)
            {
                user = new AppUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true
                };

                var result = await _userManager.CreateAsync(
                    user, Password);

                if (!result.Succeeded)
                    throw new Exception(string.Join(", ",
                        result.Errors.Select(x => x.Description)));
            }

            if (!await _userManager.IsInRoleAsync(user, item.Role))
            {
                var roleResult = await _userManager.AddToRoleAsync(
                    user, item.Role);

                if (!roleResult.Succeeded)
                    throw new Exception(string.Join(", ",
                        roleResult.Errors.Select(x => x.Description)));
            }

            var employee = await _context.Employee
                .FirstOrDefaultAsync(x =>
                    x.ApplicationUserId == user.Id);

            if (employee != null)
            {
                // Keep reporting manager aligned with the seeder
                if (employee.ReportingManagerId != reportingManagerId)
                {
                    employee.ReportingManagerId = reportingManagerId;
                    await _context.SaveChangesAsync();
                }

                return employee;
            }

            if (await _context.Employee.AnyAsync(
                x => x.EmployeeCode == employeeCode))
                throw new Exception(
                    $"Employee code {employeeCode} already exists.");

            var nameParts = item.Name.Split(
                ' ', 2, StringSplitOptions.RemoveEmptyEntries);

            employee = new Employee
            {
                ApplicationUserId = user.Id,
                EmployeeCode = employeeCode,

                FirstName = nameParts[0],
                LastName = nameParts.Length > 1
                    ? nameParts[1]
                    : null,

                DepartmentId = item.DepartmentId,
                DesignationId = item.DesignationId,
                ReportingManagerId = reportingManagerId,

                JoiningDate = new DateTime(2024, 1, 1),
                EmployeeType = "Permanent",
                EmploymentStatus = "Active",

                OfficialEmail = email,
                Gender = "Other",
                MobileNo = $"900000{sequence:0000}",

                IsActive = true,
                CreatedBy = "admin@tsscindia.com",
                CreatedDate = DateTime.Now,

                ProfileStatus = "Complete",
                NoticePeriod = 30
            };

            _context.Employee.Add(employee);
            await _context.SaveChangesAsync();

            return employee;
        }
    }
}
