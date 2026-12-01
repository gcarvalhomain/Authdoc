using System.Security.Cryptography;
using System.Text;

namespace Authdoc.Validators;

// Secret one-time values (refresh tokens, the Microsoft state and result codes) are saved
// only as this hash, so a copy of the database cannot be used to sign in.
internal static class TokenHash
{
    public static string Compute(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
