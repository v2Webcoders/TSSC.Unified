using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using TSSC.Unified.Models;

namespace TSSC.Unified
{
    public class AgencySeeder
    {
        public static async Task SeedAsync(
        UserManager<AppUser> userManager,
        RoleManager<IdentityRole> roleManager,
        AppdbContext context)
        {
            // Ensure Agency role exists
            if (!await roleManager.RoleExistsAsync("Agency"))
            {
                var roleResult = await roleManager.CreateAsync(
                    new IdentityRole("Agency"));

                if (!roleResult.Succeeded)
                    throw new Exception(string.Join(", ",
                        roleResult.Errors.Select(e => e.Description)));
            }

            var agencies = new[]
            {
            new { Name = "IA Assess Consultants LLP", Code = "AA_100432" },
            new { Name = "Ginger Webs Pvt. Ltd.", Code = "AA100527" },
            new { Name = "INDUSLYNK TRAINING SERVICES PRIVATE LTD (MERCER METTL)", Code = "AA_100164" },
            new { Name = "Palmary Project Services Private Limited", Code = "AA_100261" },
            new { Name = "SKILLS MANTRA EDUTECH CONSULTING INDIA PVT LTD", Code = "AA_100355" },
            new { Name = "IRIS CORPORATE SOLUTIONS PRIVATE LIMITED", Code = "AA_100436" }
        };

            foreach (var item in agencies)
            {
                // Find or create Identity user
                var user = await userManager.FindByNameAsync(item.Code);

                if (user == null)
                {
                    user = new AppUser
                    {
                        UserName = item.Code,
                        Email = null,
                        EmailConfirmed = true
                    };

                    var result = await userManager.CreateAsync(user, "Temp@12345");

                    if (!result.Succeeded)
                    {
                        throw new Exception(
                            $"User creation failed for {item.Code}: " +
                            string.Join(", ", result.Errors.Select(e => e.Description)));
                    }
                }

                // Assign Agency role
                if (!await userManager.IsInRoleAsync(user, "Agency"))
                {
                    var roleResult = await userManager.AddToRoleAsync(user, "Agency");

                    if (!roleResult.Succeeded)
                        throw new Exception(string.Join(", ",
                            roleResult.Errors.Select(e => e.Description)));
                }

                // Create AssessmentAgency record if not already present
                var agencyExists = await context.AssessmentAgency
                    .AnyAsync(x => x.UserId == user.Id);

                if (!agencyExists)
                {
                    context.AssessmentAgency.Add(new AssessmentAgency
                    {
                        AgencyName = item.Name,
                        UserId = user.Id,
                        IsActive = true,
                        CreatedDate = DateTime.Now
                    });
                }
            }

            await context.SaveChangesAsync();
        }
    }
}
