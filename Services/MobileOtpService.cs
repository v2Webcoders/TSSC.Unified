using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Cryptography;
using TSSC.Unified.Models;

namespace TSSC.Unified.Services
{
    public class MobileOtpService
    {
        private readonly AppdbContext _context;
        private const int OtpExpiryMinutes = 10;
        private const int MaxAttempts = 5;
        private const int ResendCooldownSeconds = 60;

        private readonly PasswordHasher<GrievanceMobileVerification>
            _passwordHasher = new();

        public MobileOtpService(AppdbContext context)
        {
            _context = context;
        }

        // Generate and save mobile OTP
        public async Task<string> GenerateOtpAsync(string mobileNumber)
        {
            var now = DateTime.UtcNow;

            var existing = await _context.GrievanceMobileVerification
                .Where(x => x.MobileNumber == mobileNumber &&
                            !x.IsUsed &&
                            !x.IsVerified)
                .OrderByDescending(x => x.CreatedDate)
                .FirstOrDefaultAsync();

            if (existing != null)
            {
                var secondsElapsed =
                    (now - existing.CreatedDate).TotalSeconds;

                if (secondsElapsed < ResendCooldownSeconds)
                {
                    throw new InvalidOperationException(
                        "Please wait before requesting another OTP.");
                }

                existing.IsUsed = true;
            }

            string otp = RandomNumberGenerator
                .GetInt32(100000, 1000000)
                .ToString();

            var verification = new GrievanceMobileVerification
            {
                MobileNumber = mobileNumber,
                ExpiresAt = now.AddMinutes(OtpExpiryMinutes),
                IsVerified = false,
                IsUsed = false,
                AttemptCount = 0,
                CreatedDate = now
            };

            verification.OtpHash =
                _passwordHasher.HashPassword(verification, otp);

            _context.GrievanceMobileVerification.Add(verification);

            await _context.SaveChangesAsync();

            // Return plain OTP only for sending through SMS gateway.
            return otp;
        }

        // Verify mobile OTP
        public async Task<bool> VerifyOtpAsync(
            string mobileNumber,
            string enteredOtp)
        {
            var now = DateTime.UtcNow;

            var verification =
                await _context.GrievanceMobileVerification
                    .Where(x => x.MobileNumber == mobileNumber &&
                                !x.IsUsed &&
                                !x.IsVerified)
                    .OrderByDescending(x => x.CreatedDate)
                    .FirstOrDefaultAsync();

            if (verification == null)
                return false;

            if (verification.ExpiresAt <= now)
                return false;

            if (verification.AttemptCount >= MaxAttempts)
                return false;

            verification.AttemptCount++;

            var result = _passwordHasher.VerifyHashedPassword(
                verification,
                verification.OtpHash,
                enteredOtp
            );

            if (result == PasswordVerificationResult.Failed)
            {
                await _context.SaveChangesAsync();
                return false;
            }

            verification.IsVerified = true;
            verification.VerifiedDate = now;

            await _context.SaveChangesAsync();

            return true;
        }
    }
}
