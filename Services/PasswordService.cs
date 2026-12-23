using Microsoft.AspNetCore.Identity;

namespace Backend.Services
{
    public class PasswordService
    {
        public string HashPassword<T>(T user, string password) where T : class
        {
            var hasher = new PasswordHasher<T>();
            return hasher.HashPassword(user, password);
        }
        public bool VerifyPassword<T>(T user,string hashedPassword,string password) where T : class
        {
            var hasher = new PasswordHasher<T>();
            return hasher.VerifyHashedPassword(user, hashedPassword, password) == PasswordVerificationResult.Success;
        }
    }
}
