namespace TSSC.Unified.Models
{
    public class TrainingCenterImage
    {
        public int Id { get; set; }

        public int TrainingCenterId { get; set; }

        public string ImagePath { get; set; }

        public DateTime CreatedDate { get; set; } = DateTime.Now;
    }
}
