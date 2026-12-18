using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TSSC.Unified.Models
{
    public class RegistrationFeeMaster
    {
        [Key]
        public int Id { get; set; }

        public string RegistrantCategory { get; set; }

        public string RegistrationType { get; set; }

        public string RegistrationPurpose { get; set; }

        public string JobRoleCategory { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        public bool IsActive { get; set; }

        public DateTime CreatedDate { get; set; }
    }
}
