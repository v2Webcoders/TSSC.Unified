using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using QUIZAPP.Models;
using QUIZAPP.Areas.Admin.ViewModels;
using TSSC.Unified.Models;
using Microsoft.Identity.Client;

namespace QUIZAPP
{
    public class AppdbContext : IdentityDbContext<AppUser>
    {
        private string ConnectionString { get; }
        public AppdbContext(DbContextOptions options) : base(options)
        {

        }
        public DbSet<AppUser> AppUser { get; set; }
        internal DbSet<LookupMaster> LookupMaster { get; set; }
        internal DbSet<State> State { get; set; }

        internal DbSet<District> District { get; set; }

        internal DbSet<City> City { get; set; }
        public DbSet<Dealer> Dealer { get; set; }
        public DbSet<UserLoginHistory> UserLoginHistory { get; set; }
        public DbSet<Employee> Employee { get; set; }
        public DbSet<Department> Department { get; set; }

        public DbSet<Designation> Designation { get; set; }
        public DbSet<HRPolicy> HRPolicies { get; set; }

        public DbSet<Branch> Branch { get; set; }

        public DbSet<SubBranch> SubBranch { get; set; }
        public DbSet<LeaveType> LeaveType { get; set; }
        public DbSet<LeaveRequest> LeaveRequest { get; set; }

        public DbSet<Tasks> Tasks { get; set; }
        public DbSet<LetterRegister> LetterRegister { get; set; }
        public DbSet<EmployeeLeaveBalance> EmployeeLeaveBalance { get; set; }

        public DbSet<LeaveAdjustment> LeaveAdjustment { get; set; }
        public DbSet<LeavePolicy> LeavePolicy { get; set; }

        public DbSet<EmployeeAttendance> EmployeeAttendance { get; set; }
        public DbSet<AttendanceRegularization> AttendanceRegularization { get; set; }
        public DbSet<ODRequest> ODRequest { get; set; }
        public DbSet<Holiday> Holiday { get; set; }

        public DbSet<Reimbursement> Reimbursement { get; set; }
        public DbSet<Reimbursements> Reimbursements { get; set; }
        public DbSet<EmployeeHierarchy> EmployeeHierarchy { get; set; }


        //for certificate generation--------------------------------------------------------------
        public DbSet<Certificate> Certificate { get; set; }
        public DbSet<CertificateGeneration> CertificateGeneration { get; set; }
        public DbSet<CertificateGenerationDetail> CertificateGenerationDetail { get; set; }
        //for add JobRole module--------------------------------------------------------------
        public DbSet<JobRole> JobRoles { get; set; }
        public DbSet<JobRoleDocument> JobRoleDocuments { get; set; }
        public DbSet<SubSector> SubSectors { get; set; }

        //for add trainer module--------------------------------------------------------------
        public DbSet<TrainerRegistration> TrainerRegistration { get; set; }


        public DbSet<TrainerRegistrationQualification> TrainerRegistrationQualification { get; set; }


        //public DbSet<Certificate> Certificates { get; set; }
        //----------------------------------------------------------------------------------------
        public DbSet<TPRegistration> TPRegistrations { get; set; }
        public DbSet<TPRegistrationDocument> TPRegistrationDocuments { get; set; }


        public DbSet<TrainerRegistrationExperience> TrainerRegistrationExperience { get; set; }


        public DbSet<TrainerRegistrationDocument> TrainerRegistrationDocument { get; set; }

        public DbSet<BatchMaster> BatchMaster { get; set; }
        public DbSet<BatchMasterTrainer> BatchMasterTrainers { get; set; }
        public DbSet<ScreeningSchedule> ScreeningSchedule { get; set; }
        public DbSet<AssessmentAgency> AssessmentAgency { get; set; }


        public DbSet<CertificateGenerationAssessmentDetail> CertificateGenerationAssessmentDetail{ get; set; }
        public DbSet<TPWorkflowApprover> TPWorkflowApprovers { get; set; }


        // ------------------------- GRIEVANCE MODULE---------------------------------------
        public DbSet<Grievance> Grievance { get; set; }

        public DbSet<GrievanceEmailVerification> GrievanceEmailVerification { get; set; }
        // ------------------------- JOBROLES AND TC APPROVAL MODULE---------------------------------------
        public DbSet<Scheme> Scheme { get; set; }
        public DbSet<Project> Project { get; set; }
        public DbSet<TrainingCenter> TrainingCenter { get; set; }

        public DbSet<Batch> Batches { get; set; }
        public DbSet<Candidate> Candidates { get; set; }
        public DbSet<BatchCandidate> BatchCandidates { get; set; }
        public DbSet<BatchMonitoring> BatchMonitorings { get; set; }
        public DbSet<BatchMonitoringReport> BatchMonitoringReports { get; set; }
        public DbSet<CEOApproval> CEOApprovals { get; set; }
        public DbSet<CEODecision> CEODecisions { get; set; }

        public DbSet<KpiMaster> KpiMasters { get; set; }
        public DbSet<StandardsHeadApproval> StandardsHeadApprovals { get; set; }
        public DbSet<MembershipFeePlan> MembershipFeePlans { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<TPEmailLog> TPEmailLogs { get; set; }
        public DbSet<BatchUploadLog> BatchUploadLogs { get; set; }
        public DbSet<BatchAuditLog> BatchAuditLogs { get; set; }
        public DbSet<BatchAttendanceUpload> BatchAttendanceUploads
        { get; set; }
        public DbSet<ProjectAllocation> ProjectAllocation { get; set; }
        public DbSet<BatchAttendance> BatchAttendances { get; set; }
        public DbSet<AdminProject> AdminProjects { get; set; }
        public DbSet<ProjectType> ProjectType { get; set; }
        public DbSet<ProjectCandidateRegistration> ProjectCandidateRegistrations { get; set; }
        public DbSet<BatchWeeklySubmission> BatchWeeklySubmissions { get; set; }
        public DbSet<BatchWeeklyMedia> BatchWeeklyMedia { get; set; }
        public DbSet<BatchWeeklyCandidateAttendance> BatchWeeklyCandidateAttendance { get; set; }
        public DbSet<BatchAssessmentSchedule> BatchAssessmentSchedules { get; set; }
        public DbSet<BatchAssessmentResult> BatchAssessmentResults { get; set; }
        public DbSet<BatchAssessmentUpload> BatchAssessmentUploads { get; set; }
       public DbSet<BatchCertificate> BatchCertificates { get; set; }
        public DbSet<BatchPayment> BatchPayments { get; set; }
        public DbSet<BatchClosure> BatchClosures { get; set; }
        public DbSet<ProjectClosure> ProjectClosures { get; set; }
        public DbSet<BatchMonitoringFlag> BatchMonitoringFlags { get; set; }
        public DbSet<BatchInspectionReport> BatchInspectionReports { get; set; }

        public DbSet<GovProjectSetup> GovProjectSetups { get; set; }
        public DbSet<GovProjectTarget> GovProjectTargets { get; set; }
        public DbSet<GovProjectMilestone> GovProjectMilestones { get; set; }

        public DbSet<GovProjectClaim> GovProjectClaims { get; set; }
        public DbSet<GovFundRelease> GovFundReleases { get; set; }
        public DbSet<GovClaimLog> GovClaimLogs { get; set; }
        public DbSet<GovProjectClosure> GovProjectClosures { get; set; }

        public DbSet<AgencyResultSubmission> AgencyResultSubmissions { get; set; }


        protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<CEOApproval>(entity =>
        {
            entity.HasNoKey();
            entity.ToView("vw_CEOApprovals", "dbo");
        });

        modelBuilder.Entity<CEODecision>().HasNoKey().ToView("vw_CEODecisions");

        modelBuilder.Entity<StandardsHeadApproval>(entity =>
        {
            entity.HasNoKey();
            entity.ToView("vw_StandardsHeadApprovals", "dbo");
        });
            // Batch Attendance Upload relationship
            modelBuilder.Entity<BatchAttendanceUpload>(entity =>
            {
                entity.ToTable("BatchAttendanceUploads");

                entity.HasKey(x => x.Id);

                entity.HasOne(x => x.Batch)
                    .WithMany(x => x.AttendanceUploads)
                    .HasForeignKey(x => x.BatchRecordId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
}
    
    }
