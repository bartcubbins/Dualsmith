// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;

namespace Dualsmith.Core.Remote;

/// <summary>
/// One-time pairing code shown on the PC. It is never transmitted: both sides prove that they know it. The proof covers
/// the certificate, which prevents man-in-the-middle attacks. Brute-forcing a captured proof takes far longer than the
/// code is valid.
/// </summary>
public static class PairingCode
{
    // Without letters that can be confused with digits.
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int Length = 8;
    public const int NonceLength = 16;
    private const int Rounds = 200_000;

    public static string Create() => RandomNumberGenerator.GetString(Alphabet, Length);

    /// <summary>Split into two halves for readability.</summary>
    public static string Show(string code) => $"{code[..(Length / 2)]}-{code[(Length / 2)..]}";

    /// <summary>Parses user input, null if it is not a complete code.</summary>
    public static string? Read(string text)
    {
        var code = string.Concat(text
            .ToUpperInvariant()
            .Where(c => c is not (' ' or '-'))
            .Select(c => c switch { 'O' => '0', 'I' or 'L' => '1', _ => c }));
        return code.Length == Length && code.All(Alphabet.Contains) ? code : null;
    }

    /// <summary>Deliberately slow key derivation.</summary>
    public static byte[] Key(string code, byte[] pcNonce, byte[] phoneNonce)
    {
        byte[] salt = [.. pcNonce, .. phoneNonce];
        return Rfc2898DeriveBytes.Pbkdf2(Encoding.ASCII.GetBytes(code), salt, Rounds, HashAlgorithmName.SHA256, 32);
    }

    public static byte[] PhoneProof(byte[] key, byte[] fingerprint, string phoneId) =>
        Proof(key, "phone", fingerprint, Encoding.UTF8.GetBytes(phoneId));

    public static byte[] PcProof(byte[] key, byte[] fingerprint, byte[] token) => Proof(key, "pc", fingerprint, token);

    private static byte[] Proof(byte[] key, string side, byte[] fingerprint, byte[] about)
    {
        byte[] all = [.. Encoding.ASCII.GetBytes(side), 0, .. fingerprint, .. about];
        return HMACSHA256.HashData(key, all);
    }
}
