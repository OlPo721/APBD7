using System.Data;
using APBD7.DTOs;
using Microsoft.Data.SqlClient;

namespace APBD7.Services
{
    public class AppointmentService
    {
        private readonly string _connectionString;

        public AppointmentService(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                                ?? throw new InvalidOperationException("Missing DefaultConnection");
        }

        public async Task<List<AppointmentListDto>> GetAppointmentsAsync(string? status, string? patientLastName)
        {
            var result = new List<AppointmentListDto>();

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            await using var command = new SqlCommand("""
                SELECT
                    a.IdAppointment,
                    a.AppointmentDate,
                    a.Status,
                    a.Reason,
                    p.FirstName + N' ' + p.LastName AS PatientFullName,
                    p.Email AS PatientEmail
                FROM dbo.Appointments a
                JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                WHERE (@Status IS NULL OR a.Status = @Status)
                  AND (@PatientLastName IS NULL OR p.LastName = @PatientLastName)
                ORDER BY a.AppointmentDate;
                """, connection);

            command.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value =
                (object?)status ?? DBNull.Value;

            command.Parameters.Add("@PatientLastName", SqlDbType.NVarChar, 80).Value =
                (object?)patientLastName ?? DBNull.Value;

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                result.Add(new AppointmentListDto
                {
                    IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                    AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                    Status = reader.GetString(reader.GetOrdinal("Status")),
                    Reason = reader.GetString(reader.GetOrdinal("Reason")),
                    PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                    PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail"))
                });
            }

            return result;
        }

        public async Task<AppointmentDetailsDto?> GetAppointmentByIdAsync(int idAppointment)
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            await using var command = new SqlCommand("""
                SELECT
                    a.IdAppointment,
                    a.AppointmentDate,
                    a.Status,
                    a.Reason,
                    a.InternalNotes,
                    a.CreatedAt,
                    p.IdPatient,
                    p.FirstName + N' ' + p.LastName AS PatientFullName,
                    p.Email AS PatientEmail,
                    p.PhoneNumber,
                    d.IdDoctor,
                    d.FirstName + N' ' + d.LastName AS DoctorFullName,
                    d.LicenseNumber,
                    s.Name AS SpecializationName
                FROM dbo.Appointments a
                JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                JOIN dbo.Doctors d ON d.IdDoctor = a.IdDoctor
                JOIN dbo.Specializations s ON s.IdSpecialization = d.IdSpecialization
                WHERE a.IdAppointment = @IdAppointment;
                """, connection);

            command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;

            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return null;

            return new AppointmentDetailsDto
            {
                IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                Status = reader.GetString(reader.GetOrdinal("Status")),
                Reason = reader.GetString(reader.GetOrdinal("Reason")),
                InternalNotes = reader.IsDBNull(reader.GetOrdinal("InternalNotes"))
                    ? null
                    : reader.GetString(reader.GetOrdinal("InternalNotes")),
                CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt")),

                IdPatient = reader.GetInt32(reader.GetOrdinal("IdPatient")),
                PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail")),
                PatientPhoneNumber = reader.GetString(reader.GetOrdinal("PhoneNumber")),

                IdDoctor = reader.GetInt32(reader.GetOrdinal("IdDoctor")),
                DoctorFullName = reader.GetString(reader.GetOrdinal("DoctorFullName")),
                DoctorLicenseNumber = reader.GetString(reader.GetOrdinal("LicenseNumber")),
                SpecializationName = reader.GetString(reader.GetOrdinal("SpecializationName"))
            };
        }

        public async Task<(bool Success, int? NewId, int StatusCode, string? Error)> CreateAppointmentAsync(CreateAppointmentRequestDto dto)
        {
            if (dto.AppointmentDate <= DateTime.Now)
                return (false, null, 400, "Appointment date cannot be in the past.");

            if (string.IsNullOrWhiteSpace(dto.Reason))
                return (false, null, 400, "Reason is required.");

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            if (!await PatientExistsAndActiveAsync(connection, dto.IdPatient))
                return (false, null, 400, "Patient does not exist or is inactive.");

            if (!await DoctorExistsAndActiveAsync(connection, dto.IdDoctor))
                return (false, null, 400, "Doctor does not exist or is inactive.");

            if (await DoctorHasConflictAsync(connection, dto.IdDoctor, dto.AppointmentDate, null))
                return (false, null, 409, "Doctor already has another scheduled appointment at this time.");

            await using var command = new SqlCommand("""
                INSERT INTO dbo.Appointments
                    (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
                VALUES
                    (@IdPatient, @IdDoctor, @AppointmentDate, @Status, @Reason);

                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """, connection);

            command.Parameters.Add("@IdPatient", SqlDbType.Int).Value = dto.IdPatient;
            command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = dto.IdDoctor;
            command.Parameters.Add("@AppointmentDate", SqlDbType.DateTime2).Value = dto.AppointmentDate;
            command.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value = "Scheduled";
            command.Parameters.Add("@Reason", SqlDbType.NVarChar, 250).Value = dto.Reason;

            var newId = (int)(await command.ExecuteScalarAsync())!;

            return (true, newId, 201, null);
        }

        public async Task<(bool Success, int StatusCode, string? Error)> UpdateAppointmentAsync(int idAppointment, UpdateAppointmentRequestDto dto)
        {
            if (!IsValidStatus(dto.Status))
                return (false, 400, "Status must be one of: Scheduled, Completed, Cancelled.");

            if (dto.AppointmentDate <= DateTime.Now)
                return (false, 400, "Appointment date cannot be in the past.");

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var existing = await GetAppointmentMetaAsync(connection, idAppointment);
            if (existing == null)
                return (false, 404, "Appointment not found.");

            if (!await PatientExistsAndActiveAsync(connection, dto.IdPatient))
                return (false, 400, "Patient does not exist or is inactive.");

            if (!await DoctorExistsAndActiveAsync(connection, dto.IdDoctor))
                return (false, 400, "Doctor does not exist or is inactive.");

            if (string.Equals(existing.Value.Status, "Completed", StringComparison.OrdinalIgnoreCase)
                && existing.Value.AppointmentDate != dto.AppointmentDate)
            {
                return (false, 409, "Completed appointment date cannot be changed.");
            }

            if (await DoctorHasConflictAsync(connection, dto.IdDoctor, dto.AppointmentDate, idAppointment))
                return (false, 409, "Doctor already has another scheduled appointment at this time.");

            await using var command = new SqlCommand("""
                UPDATE dbo.Appointments
                SET
                    IdPatient = @IdPatient,
                    IdDoctor = @IdDoctor,
                    AppointmentDate = @AppointmentDate,
                    Status = @Status,
                    Reason = @Reason,
                    InternalNotes = @InternalNotes
                WHERE IdAppointment = @IdAppointment;
                """, connection);

            command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;
            command.Parameters.Add("@IdPatient", SqlDbType.Int).Value = dto.IdPatient;
            command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = dto.IdDoctor;
            command.Parameters.Add("@AppointmentDate", SqlDbType.DateTime2).Value = dto.AppointmentDate;
            command.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value = dto.Status;
            command.Parameters.Add("@Reason", SqlDbType.NVarChar, 250).Value = dto.Reason;
            command.Parameters.Add("@InternalNotes", SqlDbType.NVarChar, 500).Value =
                (object?)dto.InternalNotes ?? DBNull.Value;

            await command.ExecuteNonQueryAsync();

            return (true, 200, null);
        }

        public async Task<(bool Success, int StatusCode, string? Error)> DeleteAppointmentAsync(int idAppointment)
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var existing = await GetAppointmentMetaAsync(connection, idAppointment);
            if (existing == null)
                return (false, 404, "Appointment not found.");

            if (string.Equals(existing.Value.Status, "Completed", StringComparison.OrdinalIgnoreCase))
                return (false, 409, "Completed appointment cannot be deleted.");

            await using var command = new SqlCommand("""
                DELETE FROM dbo.Appointments
                WHERE IdAppointment = @IdAppointment;
                """, connection);

            command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;

            await command.ExecuteNonQueryAsync();

            return (true, 204, null);
        }

        private async Task<bool> PatientExistsAndActiveAsync(SqlConnection connection, int idPatient)
        {
            await using var command = new SqlCommand("""
                SELECT COUNT(1)
                FROM dbo.Patients
                WHERE IdPatient = @IdPatient AND IsActive = 1;
                """, connection);

            command.Parameters.Add("@IdPatient", SqlDbType.Int).Value = idPatient;

            var result = (int)(await command.ExecuteScalarAsync())!;
            return result > 0;
        }

        private async Task<bool> DoctorExistsAndActiveAsync(SqlConnection connection, int idDoctor)
        {
            await using var command = new SqlCommand("""
                SELECT COUNT(1)
                FROM dbo.Doctors
                WHERE IdDoctor = @IdDoctor AND IsActive = 1;
                """, connection);

            command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = idDoctor;

            var result = (int)(await command.ExecuteScalarAsync())!;
            return result > 0;
        }

        private async Task<bool> DoctorHasConflictAsync(SqlConnection connection, int idDoctor, DateTime appointmentDate, int? excludedAppointmentId)
        {
            await using var command = new SqlCommand("""
                SELECT COUNT(1)
                FROM dbo.Appointments
                WHERE IdDoctor = @IdDoctor
                  AND AppointmentDate = @AppointmentDate
                  AND Status = N'Scheduled'
                  AND (@ExcludedAppointmentId IS NULL OR IdAppointment <> @ExcludedAppointmentId);
                """, connection);

            command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = idDoctor;
            command.Parameters.Add("@AppointmentDate", SqlDbType.DateTime2).Value = appointmentDate;
            command.Parameters.Add("@ExcludedAppointmentId", SqlDbType.Int).Value =
                (object?)excludedAppointmentId ?? DBNull.Value;

            var result = (int)(await command.ExecuteScalarAsync())!;
            return result > 0;
        }

        private async Task<(string Status, DateTime AppointmentDate)?> GetAppointmentMetaAsync(SqlConnection connection, int idAppointment)
        {
            await using var command = new SqlCommand("""
                SELECT Status, AppointmentDate
                FROM dbo.Appointments
                WHERE IdAppointment = @IdAppointment;
                """, connection);

            command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;

            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return null;

            var status = reader.GetString(reader.GetOrdinal("Status"));
            var appointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate"));

            return (status, appointmentDate);
        }

        private static bool IsValidStatus(string status)
        {
            return status == "Scheduled" || status == "Completed" || status == "Cancelled";
        }
    }
}