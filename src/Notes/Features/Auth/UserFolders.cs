using System.Security.Cryptography;
using System.Text;

namespace Notes.Features.Auth;

/// <summary>
/// The folders the app keeps for each user in its data (their unfinished uploads, their preferences), named after their id (Keycloak's
/// <c>sub</c>, docs/development/user-input.md, Users).
/// </summary>
public static class UserFolders
{
    /// <summary>The user id itself if it is safe to use as a folder name (Keycloak ids are), otherwise a hash of it.</summary>
    public static string NameOf(string userId)
        => userId.Length is > 0 and <= 64 && userId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? userId
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId)));
}
