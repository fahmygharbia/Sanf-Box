namespace SanfBox.Application.Accounts;

/// <summary>
/// A password hash, one way. There is no method that returns a password: the only question this can
/// answer is whether a typed password is the one that was stored.
/// </summary>
public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string hash);
}
