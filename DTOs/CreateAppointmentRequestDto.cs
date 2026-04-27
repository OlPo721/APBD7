using System.ComponentModel.DataAnnotations;

namespace APBD7.DTOs

{

    public class CreateAppointmentRequestDto

    {

        [Range(1, int.MaxValue)]

        public int IdPatient { get; set; }

        [Range(1, int.MaxValue)]

        public int IdDoctor { get; set; }

        public DateTime AppointmentDate { get; set; }

        [Required]

        [MaxLength(250)]

        public string Reason { get; set; } = string.Empty;

    }

}