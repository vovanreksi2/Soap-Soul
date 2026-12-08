using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Api.Services;

/// <summary>The settings shared by every device (today only the hourly rate), shared by the REST API and the MCP server.</summary>
public sealed class SettingsService(SoapAndSoulDbContext db)
{
    public async Task<SettingsDto> GetAsync(CancellationToken ct) => (await db.Settings.AsNoTracking().FirstAsync(ct)).ToDto();

    public async Task<SaveOutcome<SettingsDto>> SaveAsync(SettingsDto dto, CancellationToken ct)
    {
        var errors = SettingsValidator.Validate(dto);
        if (!errors.IsValid) return new SaveOutcome<SettingsDto>.Invalid(errors);

        var entity = await db.Settings.FirstAsync(ct);
        if (entity.Version != dto.Version) return new SaveOutcome<SettingsDto>.Conflict(entity.ToDto());

        entity.HourlyRate = dto.HourlyRate;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        entity.Version = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return new SaveOutcome<SettingsDto>.Conflict(await GetAsync(ct));
        }
        return new SaveOutcome<SettingsDto>.Saved(entity.ToDto(), Created: false);
    }
}
