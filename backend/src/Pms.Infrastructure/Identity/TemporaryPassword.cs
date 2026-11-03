using System.Security.Cryptography;

namespace Pms.Infrastructure.Identity;

/// <summary>Random temporary passwords that always satisfy the policy (upper, lower, digit, special; 8+ characters).</summary>
public static class TemporaryPassword
{
    // Look-alike characters (O/0, l/1/I) are left out because HR reads these out or types them into a chat.
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Special = "!@#$%*?";

    public static string Generate(int length = 12)
    {
        if (length < 8)
            throw new ArgumentOutOfRangeException(nameof(length), "A password needs at least 8 characters.");

        var all = Upper + Lower + Digits + Special;
        var chars = new char[length];
        chars[0] = Pick(Upper);
        chars[1] = Pick(Lower);
        chars[2] = Pick(Digits);
        chars[3] = Pick(Special);
        for (var i = 4; i < length; i++)
            chars[i] = Pick(all);

        RandomNumberGenerator.Shuffle(chars.AsSpan()); // so the guaranteed characters are not always first
        return new string(chars);
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
}
