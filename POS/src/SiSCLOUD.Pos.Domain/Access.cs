namespace SiSCLOUD.Pos.Domain;

public static class Access
{
    public static bool CanManageCatalog(UserRole role) => role >= UserRole.Encargado;

    public static bool CanVoid(UserRole role) => role >= UserRole.Encargado;

    public static bool CanSeeReports(UserRole role) => role >= UserRole.Encargado;

    public static bool CanManageSettings(UserRole role) => role == UserRole.Administrador;

    public static bool CanManageUsers(UserRole role) => role == UserRole.Administrador;
}

public static class Documents
{
    public static string? NormalizeCuit(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var digits = new string(value.Where(char.IsDigit).ToArray());
        if (digits.Length != 11 || !IsValidCuit(digits))
            throw new DomainException("El CUIT tiene que tener 11 dígitos y un verificador válido.");

        return $"{digits[..2]}-{digits[2..10]}-{digits[10]}";
    }

    public static bool IsValidCuit(string digits)
    {
        if (digits.Length != 11 || digits.Any(c => !char.IsDigit(c)))
            return false;

        int[] weights = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        var sum = 0;
        for (var i = 0; i < weights.Length; i++)
            sum += (digits[i] - '0') * weights[i];

        var mod = sum % 11;
        var check = mod == 0 ? 0 : 11 - mod;
        if (check == 10)
            return false;

        return check == digits[10] - '0';
    }
}
