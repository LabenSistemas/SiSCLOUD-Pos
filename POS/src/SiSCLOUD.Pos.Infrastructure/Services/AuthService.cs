using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Infrastructure.Services;

public sealed class AuthService
{
    private readonly IDbContextFactory<PosDbContext> _factory;

    public AuthService(IDbContextFactory<PosDbContext> factory) => _factory = factory;

    public async Task<Session> LoginAsync(string username, string password, int? terminalId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            throw new DomainException("Ingresá usuario y clave.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var key = username.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == key, ct);
        if (user is null || !user.IsActive || !PasswordHasher.Verify(password, user.PasswordHash))
            throw new DomainException("Usuario o clave incorrectos.");

        var terminal = terminalId is int id
            ? await db.Terminals.FirstOrDefaultAsync(t => t.Id == id && t.IsActive, ct)
            : null;
        terminal ??= await db.Terminals.OrderBy(t => t.Id).FirstOrDefaultAsync(t => t.IsActive, ct)
            ?? throw new DomainException("No hay un punto de venta activo.");

        return new Session(user.Id, user.Username, user.DisplayName, user.Role, terminal.Id, terminal.Description, terminal.PointOfSale);
    }

    public async Task<IReadOnlyList<UserRow>> UsersAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Users.AsNoTracking().OrderBy(u => u.DisplayName)
            .Select(u => new UserRow(u.Id, u.Username, u.DisplayName, u.Role, u.IsActive))
            .ToListAsync(ct);
    }

    public async Task SaveUserAsync(UserRole actor, int? id, string username, string displayName, UserRole role, string? password, bool active, CancellationToken ct = default)
    {
        if (!Access.CanManageUsers(actor))
            throw new DomainException("Solo un administrador puede editar usuarios.");
        if (string.IsNullOrWhiteSpace(displayName))
            throw new DomainException("El nombre para mostrar es obligatorio.");

        var normalized = (username ?? "").Trim().ToLowerInvariant();
        if (normalized.Length < 3 || normalized.Any(c => !char.IsLetterOrDigit(c)))
            throw new DomainException("El usuario tiene que tener al menos 3 letras o números, sin espacios.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        if (await db.Users.AnyAsync(u => u.Username.ToLower() == normalized && u.Id != (id ?? 0), ct))
            throw new DomainException("Ese usuario ya existe.");

        var user = id is int existing
            ? await db.Users.FirstAsync(u => u.Id == existing, ct)
            : new AppUser();
        if (id is null && string.IsNullOrWhiteSpace(password))
            throw new DomainException("La clave es obligatoria para un usuario nuevo.");
        if (!string.IsNullOrWhiteSpace(password) && password.Trim().Length < 6)
            throw new DomainException("La clave tiene que tener al menos 6 caracteres.");

        user.Username = normalized;
        user.DisplayName = displayName.Trim();
        user.Role = role;
        user.IsActive = active;
        if (!string.IsNullOrWhiteSpace(password))
            user.PasswordHash = PasswordHasher.Hash(password.Trim());
        if (id is null)
            db.Users.Add(user);

        await GuardLastAdminAsync(db, user, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(int userId, string current, string next, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(next) || next.Trim().Length < 6)
            throw new DomainException("La clave nueva tiene que tener al menos 6 caracteres.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        if (!PasswordHasher.Verify(current, user.PasswordHash))
            throw new DomainException("La clave actual no coincide.");
        user.PasswordHash = PasswordHasher.Hash(next.Trim());
        await db.SaveChangesAsync(ct);
    }

    private static async Task GuardLastAdminAsync(PosDbContext db, AppUser user, CancellationToken ct)
    {
        var admins = await db.Users.Where(u => u.Role == UserRole.Administrador && u.IsActive).ToListAsync(ct);
        var still = admins.Where(a => a.Id != user.Id).Count() + (user.Role == UserRole.Administrador && user.IsActive ? 1 : 0);
        if (still == 0)
            throw new DomainException("Tiene que quedar al menos un administrador activo.");
    }
}
