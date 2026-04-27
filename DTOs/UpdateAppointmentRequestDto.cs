using System.ComponentModel.DataAnnotations;

namespace APBD7.DTOs
{
    public class UpdateAppointmentRequestDto
    {
        [Range(1, int.MaxValue)]
        public int IdPatient { get; set; }

        [Range(1, int.MaxValue)]
        public int IdDoctor { get; set; }

        public DateTime AppointmentDate { get; set; }

        [Required]
        public string Status { get; set; } = string.Empty;

        [Required]
        [MaxLength(250)]
        public string Reason { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? InternalNotes { get; set; }
    }
}