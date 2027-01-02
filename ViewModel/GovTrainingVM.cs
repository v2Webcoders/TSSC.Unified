namespace TSSC.Unified.ViewModel
{
    public class GovTrainerOptionVM { public int Id { get; set; } public string Name { get; set; } = ""; public string? JobRole { get; set; } public string? Status { get; set; } }
    public class GovAttendanceUploadVM { public int Id { get; set; } public string FileName { get; set; } = ""; public DateTime UploadedOn { get; set; } public string? UploadedBy { get; set; } public int Marked { get; set; } public bool IsCurrent { get; set; } }
    public class GovAttendanceRowVM
    {
        public string? CandidateId { get; set; }
        public string Name { get; set; } = "";
        public int Marked { get; set; }
        public int Present { get; set; }
        public int Leave { get; set; }
        public decimal Pct => Marked == 0 ? 0 : Math.Round(Present * 100m / Marked, 1);
    }
    public class GovMediaVM { public int Id { get; set; } public string Type { get; set; } = ""; public string? Name { get; set; } public string? Url { get; set; } }
    public class GovWeekVM { public int WeekNo { get; set; } public DateTime Start { get; set; } public DateTime End { get; set; } public bool IsOpen { get; set; } public List<GovMediaVM> Media { get; set; } = new(); }

    public class GovTrainingPageVM
    {
        public PiaBatchVM Batch { get; set; } = new();
        public int? TrainerId { get; set; }
        public string? TrainerName { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public DateTime? CompletedOn { get; set; }
        public string? ReturnRemarks { get; set; }
        public string? TpRemarks { get; set; }
        public List<GovTrainerOptionVM> Trainers { get; set; } = new();
        public List<GovAttendanceUploadVM> Uploads { get; set; } = new();
        public List<GovAttendanceRowVM> Candidates { get; set; } = new();
        public List<GovWeekVM> Weeks { get; set; } = new();
        public List<string> Errors { get; set; } = new();
        public bool IsOpen => SubmittedOn == null && CompletedOn == null;
        public string Status => CompletedOn != null ? "Approved" : SubmittedOn != null ? "Waiting for verification"
                              : ReturnRemarks != null ? "Returned" : Uploads.Count > 0 ? "In progress" : "Not started";
        public List<int> MissingWeeks => Weeks.Where(w => !w.Media.Any(m => m.Type == "Photo")).Select(w => w.WeekNo).ToList();
    }

    public class GovTrainingListRowVM { public PiaBatchVM Batch { get; set; } = new(); public string Status { get; set; } = ""; public decimal? AvgPct { get; set; } }

    public class GovGrievanceVM
    {
        public int Id { get; set; }
        public string BatchCode { get; set; } = "";
        public string RaisedBy { get; set; } = "";
        public string Name { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Details { get; set; } = "";
        public string Status { get; set; } = "";
        public string? ActionTaken { get; set; }
        public DateTime CreatedOn { get; set; }
    }
    public class GovGrievancePageVM { public List<PiaBatchVM> Batches { get; set; } = new(); public List<GovGrievanceVM> Items { get; set; } = new(); public bool CanAct { get; set; } }
}
