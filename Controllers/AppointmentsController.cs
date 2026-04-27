using APBD7.DTOs;
using APBD7.Services;
using Microsoft.AspNetCore.Mvc;

namespace APBD7.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AppointmentsController : ControllerBase
    {
        private readonly AppointmentService _service;

        public AppointmentsController(AppointmentService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<AppointmentListDto>>> GetAppointments(
            [FromQuery] string? status,
            [FromQuery] string? patientLastName)
        {
            var result = await _service.GetAppointmentsAsync(status, patientLastName);
            return Ok(result);
        }

        [HttpGet("{idAppointment:int}")]
        public async Task<ActionResult<AppointmentDetailsDto>> GetAppointment(int idAppointment)
        {
            var result = await _service.GetAppointmentByIdAsync(idAppointment);

            if (result == null)
                return NotFound(new ErrorResponseDto { Message = "Appointment not found." });

            return Ok(result);
        }

        [HttpPost]
        public async Task<ActionResult> CreateAppointment([FromBody] CreateAppointmentRequestDto dto)
        {
            var result = await _service.CreateAppointmentAsync(dto);

            if (!result.Success)
            {
                return StatusCode(result.StatusCode, new ErrorResponseDto
                {
                    Message = result.Error!
                });
            }

            return CreatedAtAction(nameof(GetAppointment),
                new { idAppointment = result.NewId },
                new { idAppointment = result.NewId });
        }

        [HttpPut("{idAppointment:int}")]
        public async Task<ActionResult> UpdateAppointment(int idAppointment, [FromBody] UpdateAppointmentRequestDto dto)
        {
            var result = await _service.UpdateAppointmentAsync(idAppointment, dto);

            if (!result.Success)
            {
                return StatusCode(result.StatusCode, new ErrorResponseDto
                {
                    Message = result.Error!
                });
            }

            return Ok(new { message = "Appointment updated successfully." });
        }

        [HttpDelete("{idAppointment:int}")]
        public async Task<ActionResult> DeleteAppointment(int idAppointment)
        {
            var result = await _service.DeleteAppointmentAsync(idAppointment);

            if (!result.Success)
            {
                return StatusCode(result.StatusCode, new ErrorResponseDto
                {
                    Message = result.Error!
                });
            }

            return NoContent();
        }
    }
}