using Backend.Models;
using Backend.Services;
using NUnit.Framework;

namespace TestProject1;

[TestFixture]
public class PasswordServiceTests
{
    private PasswordService _service = null!;
    private Employee _user = null!;

    [SetUp]
    public void SetUp()
    {
        _service = new PasswordService();
        _user = new Employee
        {
            Id = Guid.NewGuid(),
            Email = "test@example.com",
            Name = "Test User"
        };
    }

    [Test]
    public void HashPassword_Positive()
    {
        var password = "SecurePassword123!";

        var hash = _service.HashPassword(_user, password);

        Assert.That(hash, Is.Not.Null.And.Not.Empty);
        Assert.That(hash, Is.Not.EqualTo(password));
    }

    [Test]
    public void HashPassword_Negative()
    {
        var password = "";

        var hash = _service.HashPassword(_user, password);

        Assert.That(hash, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public void HashPassword_Edge()
    {
        var password = "Pässwörd_🔑_123_測試_!?@#$";

        var hash = _service.HashPassword(_user, password);

        Assert.That(hash, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public void VerifyPassword_Positive()
    {
        var password = "MySecretPassword!";
        var hash = _service.HashPassword(_user, password);

        var result = _service.VerifyPassword(_user, hash, password);

        Assert.That(result, Is.True);
    }

    [Test]
    public void VerifyPassword_Negative()
    {
        var password = "MySecretPassword!";
        var wrongPassword = "WrongPassword!";
        var hash = _service.HashPassword(_user, password);

        var result = _service.VerifyPassword(_user, hash, wrongPassword);

        Assert.That(result, Is.False);
    }

    [Test]
    public void VerifyPassword_Edge()
    {
        var password = "MySecretPassword!";
        var passwordWithSpace = "MySecretPassword! ";
        var hash = _service.HashPassword(_user, password);

        var result1 = _service.VerifyPassword(_user, hash, "mysecretpassword!");
        var result2 = _service.VerifyPassword(_user, hash, passwordWithSpace);

        Assert.That(result1, Is.False);
        Assert.That(result2, Is.False);
    }
}
