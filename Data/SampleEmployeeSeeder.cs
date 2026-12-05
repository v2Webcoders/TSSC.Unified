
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
        new("Finance", "Richa Kumari", 25, 69)
    };

            foreach (var item in employees)
            {
                // Ensure Finance role exists
                if (!await _roleManager.RoleExistsAsync(item.Role))
                {
                    var roleResult = await _roleManager.CreateAsync(
                        new IdentityRole(item.Role));

                    if (!roleResult.Succeeded)
                        throw new Exception(
                            string.Join(", ",
                                roleResult.Errors.Select(x => x.Description)));
                }

                // Validate department
                if (!await _context.Department.AnyAsync(
                    x => x.DepartmentId == item.DepartmentId))
                    throw new Exception(
                        $"Department ID {item.DepartmentId} not found.");

                // Validate designation
                if (!await _context.Designation.AnyAsync(
                    x => x.DesignationId == item.DesignationId))
                    throw new Exception(
                        $"Designation ID {item.DesignationId} not found.");

                // Find existing Identity user
                var email = "subodh+richa.kumari@v2web.in";

                var existingUser = await _userManager.FindByEmailAsync(email);

                if (existingUser == null)
                    throw new Exception(
                        $"Identity user not found: {email}");

                // Create Employee using existing Identity account
                var employee = await CreateEmployee(
                    item,
                    5,
                    null,
                    existingUser);

                Console.WriteLine(
                    $"Employee ready: {employee.EmployeeId} - {employee.FirstName} {employee.LastName}");
            }
        }

        private async Task<Employee> CreateEmployee(
            SampleEmployee item,
            int sequence,
            int? reportingManagerId,
            AppUser existingUser)
        {
            sequence = 5;

            if (existingUser == null)
                throw new Exception("Existing Identity user is required.");

            string employeeCode = $"ROLE{sequence:000}";

            // Verify existing Identity user
            var user = await _userManager.FindByIdAsync(existingUser.Id);

            if (user == null)
                throw new Exception("Existing Identity user not found.");

            // Assign role if missing
            if (!await _userManager.IsInRoleAsync(user, item.Role))
            {
                var roleResult = await _userManager.AddToRoleAsync(
                    user, item.Role);

                if (!roleResult.Succeeded)
                    throw new Exception(
                        string.Join(", ",
                            roleResult.Errors.Select(x => x.Description)));
            }

            // Check whether Employee already exists for this Identity user
            var employee = await _context.Employee
                .FirstOrDefaultAsync(x =>
                    x.ApplicationUserId == user.Id);

            if (employee != null)
            {
                if (employee.ReportingManagerId != reportingManagerId)
                {
                    employee.ReportingManagerId = reportingManagerId;
                    await _context.SaveChangesAsync();
                }

                return employee;
            }

            // Check employee code availability
            if (await _context.Employee.AnyAsync(
                x => x.EmployeeCode == employeeCode))
            {
                throw new Exception(
                    $"Employee code {employeeCode} already exists.");
            }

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

                OfficialEmail = user.Email,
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


        //public async Task SeedAsync()
        //{
        //    var employees = new List<SampleEmployee>
        //    {
        //        new("MonitoringTeam", "Arjun Malhotra", 27, 68),
        //        new("TOTTOAADMIN", "Rakesh Khanna", 27, 58),
        //        new("Finance", "Ananya Gupta", 25, 68),
        //        new("Agency", "Karan Mehta", 24, 69),
        //        new("Assessor", "Nisha Sharma", 28, 68),
        //        new("ValidationTeam", "Deepak Verma", 28, 68),
        //        new("GrievanceTeam", "Priya Nair", 26, 68),
        //        new("AffiliationTeam", "Rohit Bansal", 23, 68),
        //        new("RegionalHead", "Vikram Singh", 24, 51),
        //        new("CEO", "Rajiv Kapoor", 22, 46),
        //        new("ITAdmin", "Amit Saxena", 27, 58),
        //        new("Trainer", "Pooja Mishra", 30, 68),
        //        new("Admin", "Saurabh Jain", 27, 58),
        //        new("StandardsTeam", "Neeraj Rao", 28, 68),
        //        new("BusinessHead", "Manish Agarwal", 32, 47),
        //        new("ProjectManager", "Kavita Joshi", 30, 60),
        //        new("VerticalHead", "Sanjay Tiwari", 27, 47),
        //        new("Candidate", "Rahul Chauhan", 31, 70),
        //        new("HR", "Meera Sinha", 26, 55),
        //        new("TrainingPartner", "Sunil Yadav", 30, 58),
        //        new("RegionalOffice", "Abhishek Das", 24, 69),
        //        new("AssessmentReviewer", "Shweta Iyer", 28, 55),
        //        new("Employee", "Mohit Sharma", 25, 69),

        //        // New employees
        //        new("Employee", "Sumit S Munjal", 29, 48),
        //        new("Finance", "Richa Kumari", 25, 69),
        //        new("VerticalHead", "Praveen Sirohi", 32, 47),
        //        new("VerticalHead", "Surender Singh", 25, 50),
        //        new("VerticalHead", "Gaurav Sharma", 27, 47)
        //    };

        //    // Validate Identity roles
        //    foreach (var item in employees)
        //    {
        //        if (!await _roleManager.RoleExistsAsync(item.Role))
        //            throw new Exception(
        //                $"Identity role '{item.Role}' does not exist.");
        //    }

        //    // Validate departments
        //    foreach (var id in employees.Select(x => x.DepartmentId).Distinct())
        //    {
        //        if (!await _context.Department.AnyAsync(
        //            x => x.DepartmentId == id))
        //            throw new Exception($"Department ID {id} not found.");
        //    }

        //    // Validate designations
        //    foreach (var id in employees.Select(x => x.DesignationId).Distinct())
        //    {
        //        if (!await _context.Designation.AnyAsync(
        //            x => x.DesignationId == id))
        //            throw new Exception($"Designation ID {id} not found.");
        //    }

        //    // Create CEO first
        //    var ceoData = employees.Single(x => x.Role == "CEO");

        //    var ceo = await CreateEmployee(
        //        ceoData, 10, null);

        //    // Create HR reporting to CEO
        //    var hrData = employees.Single(x => x.Role == "HR");

        //    var hr = await CreateEmployee(
        //        hrData, 19, ceo.EmployeeId);

        //    // Create Praveen first, reporting to HR
        //    var praveenData = employees.Single(
        //        x => x.Name == "Praveen Sirohi");

        //    var praveen = await CreateEmployee(
        //        praveenData, 26, hr.EmployeeId);

        //    // Create remaining employees
        //    for (int i = 0; i < employees.Count; i++)
        //    {
        //        var item = employees[i];

        //        if (item.Role == "CEO" ||
        //            item.Role == "HR" ||
        //            item.Name == "Praveen Sirohi")
        //            continue;

        //        int? managerId = item.Name switch
        //        {
        //            "Richa Kumari" => praveen.EmployeeId,

        //            "Surender Singh" => ceo.EmployeeId,
        //            "Gaurav Sharma" => ceo.EmployeeId,

        //            _ => hr.EmployeeId
        //        };

        //        await CreateEmployee(
        //            item,
        //            i + 1,
        //            managerId);
        //    }
        //}

        //private async Task<Employee> CreateEmployee(
        //    SampleEmployee item,
        //    int sequence,
        //    int? reportingManagerId)
        //{
        //    // Unique email for every employee
        //    string email =
        //        $"subodh+{item.Name.ToLowerInvariant().Replace(" ", ".")}@v2web.in";

        //    string employeeCode = $"ROLE{sequence:000}";

        //    var user = await _userManager.FindByEmailAsync(email);

        //    if (user == null)
        //    {
        //        user = new AppUser
        //        {
        //            UserName = email,
        //            Email = email,
        //            EmailConfirmed = true
        //        };

        //        var result = await _userManager.CreateAsync(
        //            user, Password);

        //        if (!result.Succeeded)
        //            throw new Exception(string.Join(", ",
        //                result.Errors.Select(x => x.Description)));
        //    }

        //    if (!await _userManager.IsInRoleAsync(user, item.Role))
        //    {
        //        var roleResult = await _userManager.AddToRoleAsync(
        //            user, item.Role);

        //        if (!roleResult.Succeeded)
        //            throw new Exception(string.Join(", ",
        //                roleResult.Errors.Select(x => x.Description)));
        //    }

        //    var employee = await _context.Employee
        //        .FirstOrDefaultAsync(x =>
        //            x.ApplicationUserId == user.Id);

        //    if (employee != null)
        //    {
        //        // Keep reporting manager aligned with the seeder
        //        if (employee.ReportingManagerId != reportingManagerId)
        //        {
        //            employee.ReportingManagerId = reportingManagerId;
        //            await _context.SaveChangesAsync();
        //        }

        //        return employee;
        //    }

        //    if (await _context.Employee.AnyAsync(
        //        x => x.EmployeeCode == employeeCode))
        //        throw new Exception(
        //            $"Employee code {employeeCode} already exists.");

        //    var nameParts = item.Name.Split(
        //        ' ', 2, StringSplitOptions.RemoveEmptyEntries);

        //    employee = new Employee
        //    {
        //        ApplicationUserId = user.Id,
        //        EmployeeCode = employeeCode,

        //        FirstName = nameParts[0],
        //        LastName = nameParts.Length > 1
        //            ? nameParts[1]
        //            : null,

        //        DepartmentId = item.DepartmentId,
        //        DesignationId = item.DesignationId,
        //        ReportingManagerId = reportingManagerId,

        //        JoiningDate = new DateTime(2024, 1, 1),
        //        EmployeeType = "Permanent",
        //        EmploymentStatus = "Active",

        //        OfficialEmail = email,
        //        Gender = "Other",
        //        MobileNo = $"900000{sequence:0000}",

        //        IsActive = true,
        //        CreatedBy = "admin@tsscindia.com",
        //        CreatedDate = DateTime.Now,

        //        ProfileStatus = "Complete",
        //        NoticePeriod = 30
        //    };

        //    _context.Employee.Add(employee);
        //    await _context.SaveChangesAsync();

        //    return employee;
        //}
    }
}
