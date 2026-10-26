using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeXShift.Core.Services;

namespace TeXShift.Core.Tests
{
    [TestClass]
    public class TotpGeneratorTests
    {
        [TestMethod]
        public void Generate_UsesRfc6238Sha1TestVectors()
        {
            const string secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
            var timestamp = DateTimeOffset.FromUnixTimeSeconds(59);

            string code = TotpGenerator.Generate(secret, timestamp, out int remainingSeconds);

            Assert.AreEqual("287082", code);
            Assert.AreEqual(1, remainingSeconds);
        }

        [TestMethod]
        public void Generate_FindsSingleSecretInSelectedParagraph()
        {
            const string input = "Account: demo@example.com\nSecret: GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ\nPlan: free";

            string code = TotpGenerator.Generate(input, DateTimeOffset.FromUnixTimeSeconds(59), out int remainingSeconds);

            Assert.AreEqual("287082", code);
            Assert.AreEqual(1, remainingSeconds);
        }

        [TestMethod]
        public void Generate_RejectsMultipleSecretsInSelectedParagraph()
        {
            const string input = "First: GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ Second: GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJR";
            bool rejected = false;
            try
            {
                TotpGenerator.Generate(input, DateTimeOffset.FromUnixTimeSeconds(59), out _);
            }
            catch (FormatException ex)
            {
                rejected = ex.Message.Contains("multiple Base32 secrets");
            }

            Assert.IsTrue(rejected);
        }

        [TestMethod]
        public void Generate_ParsesOtpAuthUriParameters()
        {
            const string input = "otpauth://totp/Example:user?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&algorithm=SHA1&digits=8&period=60";

            string code = TotpGenerator.Generate(input, DateTimeOffset.FromUnixTimeSeconds(59), out int remainingSeconds);

            Assert.AreEqual("84755224", code);
            Assert.AreEqual(1, remainingSeconds);
        }

        [TestMethod]
        public void Generate_RejectsInvalidBase32Secret()
        {
            bool rejected = false;
            try
            {
                TotpGenerator.Generate("not-a-secret!", DateTimeOffset.FromUnixTimeSeconds(59), out _);
            }
            catch (FormatException)
            {
                rejected = true;
            }

            Assert.IsTrue(rejected);
        }
    }
}
