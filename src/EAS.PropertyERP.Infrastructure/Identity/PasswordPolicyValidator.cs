using Microsoft.AspNetCore.Identity;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>
/// M02 §7: at least 3 of 4 character classes and not a common password.
/// (Minimum length 10 is Identity's RequiredLength.)
/// </summary>
public sealed class PasswordPolicyValidator : IPasswordValidator<AppUser>
{
    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password12", "password123", "password1234", "passw0rd", "p@ssw0rd", "p@ssword1",
        "123456", "1234567890", "12345678910", "qwerty", "qwertyuiop", "qwerty1234", "qwerty12345", "asdfghjkl",
        "1q2w3e4r5t", "1qaz2wsx3edc", "zaq12wsx", "iloveyou", "iloveyou1", "welcome", "welcome1", "welcome123",
        "welcome@123", "admin", "admin123", "admin@123", "administrator", "letmein", "letmein123", "football",
        "baseball", "sunshine", "princess", "dragon", "monkey", "master", "superman", "trustno1", "abc123",
        "abcd1234", "abc@12345", "changeme", "changeme123", "pakistan", "pakistan123", "pakistan@123",
        "karachi123", "lahore123", "islamabad", "Pa$$w0rd", "Password@1", "Password@123", "Password#1",
        "Qwerty@123", "Admin@1234", "Welcome@1", "Summer2024", "Winter2024", "Spring2025", "Summer2025",
        "Autumn2025", "Winter2025", "Spring2026", "Summer2026", "Autumn2026", "eas@12345", "Eas@123456",
    };

    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        if (string.IsNullOrEmpty(password))
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordEmpty", Description = "Password is required." }));

        var errors = new List<IdentityError>();

        var classes = 0;
        if (password.Any(char.IsLower)) classes++;
        if (password.Any(char.IsUpper)) classes++;
        if (password.Any(char.IsDigit)) classes++;
        if (password.Any(c => !char.IsLetterOrDigit(c))) classes++;
        if (classes < 3)
            errors.Add(new IdentityError
            {
                Code = "PasswordClasses",
                Description = "Use at least 3 of: lowercase, uppercase, digits, symbols.",
            });

        if (CommonPasswords.Contains(password))
            errors.Add(new IdentityError { Code = "PasswordCommon", Description = "This password is too common." });

        if (!string.IsNullOrEmpty(user.Email) &&
            password.Contains(user.Email.Split('@')[0], StringComparison.OrdinalIgnoreCase) &&
            user.Email.Split('@')[0].Length >= 4)
            errors.Add(new IdentityError { Code = "PasswordContainsEmail", Description = "Password must not contain your email name." });

        return Task.FromResult(errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]));
    }
}
