using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TeXShift.Core.Services
{
    public static class TotpGenerator
    {
        public static string Generate(string input, DateTimeOffset utcNow, out int remainingSeconds)
        {
            var options = ParseInput(input);
            long unixSeconds = utcNow.ToUnixTimeSeconds();
            if (unixSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(utcNow), "The TOTP timestamp cannot be before the Unix epoch.");
            }

            long counter = unixSeconds / options.Period;
            remainingSeconds = options.Period - (int)(unixSeconds % options.Period);
            return GenerateCode(options, counter);
        }

        private static TotpOptions ParseInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                throw new FormatException("Select a Base32 secret or an otpauth://totp URI.");
            }

            string secret = input.Trim();
            var options = new TotpOptions();
            if (secret.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(secret, UriKind.Absolute, out var uri) ||
                    !string.Equals(uri.Scheme, "otpauth", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(uri.Host, "totp", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FormatException("The selected URI is not a valid TOTP URI.");
                }

                var query = ParseQuery(uri.Query);
                if (!query.TryGetValue("secret", out secret) || string.IsNullOrWhiteSpace(secret))
                {
                    throw new FormatException("The TOTP URI does not contain a secret.");
                }

                if (query.TryGetValue("algorithm", out var algorithm))
                {
                    if (string.Equals(algorithm, "SHA1", StringComparison.OrdinalIgnoreCase))
                    {
                        options.Algorithm = TotpAlgorithm.Sha1;
                    }
                    else if (string.Equals(algorithm, "SHA256", StringComparison.OrdinalIgnoreCase))
                    {
                        options.Algorithm = TotpAlgorithm.Sha256;
                    }
                    else if (string.Equals(algorithm, "SHA512", StringComparison.OrdinalIgnoreCase))
                    {
                        options.Algorithm = TotpAlgorithm.Sha512;
                    }
                    else
                    {
                        throw new FormatException("The TOTP URI uses an unsupported algorithm.");
                    }
                }

                if (query.TryGetValue("digits", out var digitsText))
                {
                    if (!int.TryParse(digitsText, NumberStyles.None, CultureInfo.InvariantCulture, out int digits) || digits < 6 || digits > 8)
                    {
                        throw new FormatException("The TOTP URI must specify between 6 and 8 digits.");
                    }

                    options.Digits = digits;
                }

                if (query.TryGetValue("period", out var periodText))
                {
                    if (!int.TryParse(periodText, NumberStyles.None, CultureInfo.InvariantCulture, out int period) || period <= 0)
                    {
                        throw new FormatException("The TOTP URI must specify a positive period.");
                    }

                    options.Period = period;
                }
            }
            else
            {
                secret = FindBase32Secret(secret);
            }

            options.Secret = DecodeBase32(secret);
            return options;
        }

        private static string FindBase32Secret(string input)
        {
            try
            {
                DecodeBase32(input);
                return input;
            }
            catch (FormatException)
            {
                var candidates = new List<string>();
                foreach (Match match in Regex.Matches(input, @"[A-Za-z2-7]{16,128}={0,6}"))
                {
                    string secretCandidate = match.Value;
                    try
                    {
                        DecodeBase32(secretCandidate);
                        if (!candidates.Exists(candidate => string.Equals(candidate, secretCandidate, StringComparison.OrdinalIgnoreCase)))
                        {
                            candidates.Add(secretCandidate);
                        }
                    }
                    catch (FormatException)
                    {
                        // Ignore unrelated text that resembles a Base32 token.
                    }
                }

                if (candidates.Count == 1)
                {
                    return candidates[0];
                }

                if (candidates.Count > 1)
                {
                    throw new FormatException("The selection contains multiple Base32 secrets. Select only the intended secret.");
                }

                throw new FormatException("Select a Base32 secret or an otpauth://totp URI.");
            }
        }

        private static Dictionary<string, string> ParseQuery(string queryString)
        {
            var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in queryString.TrimStart('?').Split('&'))
            {
                if (part.Length == 0)
                {
                    continue;
                }

                int separator = part.IndexOf('=');
                string key = separator < 0 ? part : part.Substring(0, separator);
                string value = separator < 0 ? string.Empty : part.Substring(separator + 1);
                query[Uri.UnescapeDataString(key.Replace('+', ' '))] = Uri.UnescapeDataString(value.Replace('+', ' '));
            }

            return query;
        }

        private static byte[] DecodeBase32(string value)
        {
            var normalized = new StringBuilder(value.Length);
            foreach (char character in value)
            {
                if (char.IsWhiteSpace(character) || character == '-' || character == '\u200B' || character == '\u200C' ||
                    character == '\u200D' || character == '\u2060' || character == '\uFEFF')
                {
                    continue;
                }

                if (character == '=')
                {
                    break;
                }

                normalized.Append(char.ToUpperInvariant(character));
            }

            if (normalized.Length == 0 || normalized.Length % 8 == 1 || normalized.Length % 8 == 3 ||
                normalized.Length % 8 == 6)
            {
                throw new FormatException("The selected secret is not valid Base32.");
            }

            var bytes = new List<byte>(normalized.Length * 5 / 8);
            int buffer = 0;
            int bitsInBuffer = 0;
            foreach (char character in normalized.ToString())
            {
                int value5;
                if (character >= 'A' && character <= 'Z')
                {
                    value5 = character - 'A';
                }
                else if (character >= '2' && character <= '7')
                {
                    value5 = character - '2' + 26;
                }
                else
                {
                    throw new FormatException("The selected secret is not valid Base32.");
                }

                buffer = (buffer << 5) | value5;
                bitsInBuffer += 5;
                if (bitsInBuffer >= 8)
                {
                    bitsInBuffer -= 8;
                    bytes.Add((byte)(buffer >> bitsInBuffer));
                    buffer &= (1 << bitsInBuffer) - 1;
                }
            }

            if (bytes.Count == 0)
            {
                throw new FormatException("The selected secret is not valid Base32.");
            }

            return bytes.ToArray();
        }

        private static string GenerateCode(TotpOptions options, long counter)
        {
            var counterBytes = new byte[8];
            for (int i = 0; i < counterBytes.Length; i++)
            {
                counterBytes[counterBytes.Length - 1 - i] = (byte)(counter >> (i * 8));
            }

            using (var hmac = CreateHmac(options.Algorithm, options.Secret))
            {
                byte[] hash = hmac.ComputeHash(counterBytes);
                try
                {
                    int offset = hash[hash.Length - 1] & 0x0F;
                    uint binaryCode = (uint)(((hash[offset] & 0x7F) << 24) |
                                             ((hash[offset + 1] & 0xFF) << 16) |
                                             ((hash[offset + 2] & 0xFF) << 8) |
                                             (hash[offset + 3] & 0xFF));
                    uint modulus = 1;
                    for (int i = 0; i < options.Digits; i++)
                    {
                        modulus *= 10;
                    }

                    return (binaryCode % modulus).ToString("D" + options.Digits, CultureInfo.InvariantCulture);
                }
                finally
                {
                    Array.Clear(hash, 0, hash.Length);
                    Array.Clear(counterBytes, 0, counterBytes.Length);
                    Array.Clear(options.Secret, 0, options.Secret.Length);
                }
            }
        }

        private static HMAC CreateHmac(TotpAlgorithm algorithm, byte[] secret)
        {
            switch (algorithm)
            {
                case TotpAlgorithm.Sha256:
                    return new HMACSHA256(secret);
                case TotpAlgorithm.Sha512:
                    return new HMACSHA512(secret);
                default:
                    return new HMACSHA1(secret);
            }
        }

        private sealed class TotpOptions
        {
            public byte[] Secret { get; set; }
            public TotpAlgorithm Algorithm { get; set; } = TotpAlgorithm.Sha1;
            public int Digits { get; set; } = 6;
            public int Period { get; set; } = 30;
        }

        private enum TotpAlgorithm
        {
            Sha1,
            Sha256,
            Sha512
        }
    }
}
