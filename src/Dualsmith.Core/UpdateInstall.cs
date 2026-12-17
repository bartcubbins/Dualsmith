// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;

namespace Dualsmith.Core;

/// <summary>Platform-specific installation of an update.</summary>
public interface IUpdateSetup
{
    /// <summary>Name of the release file for this platform.</summary>
    string GetFile(Version version);

    Task<byte[]> Load(Uri address);

    /// <summary>Starts the installation, which closes the app. Only returns if it fails or is cancelled.</summary>
    /// <returns>Localised error message. Empty if cancelled by the user.</returns>
    Task<string> Install(byte[] file);

    /// <summary>Text key shown during the installation.</summary>
    string Installs => "settings.UpdateInstalls";
}

/// <summary>
/// Verifies downloads using the signed list of SHA-256 checksums included in each release. File names contain the
/// version, which prevents downgrade attacks.
/// </summary>
public static class SignedSums
{
    /// <summary>Name of the checksum file and its signature.</summary>
    public const string List = "SHA256SUMS.txt", Signature = List + ".sig";

    /// <summary>Public key in PEM format.</summary>
    public static string Key
    {
        get
        {
            using var stream = typeof(SignedSums).Assembly.GetManifestResourceStream("update-key.pem")!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    /// <summary>Verifies the signature of the list and the hash of the file.</summary>
    public static bool ContainsFile(string name, byte[] file, byte[] list, byte[] signature, string key)
    {
        using var author = ECDsa.Create();
        author.ImportFromPem(key);

        if (!author.VerifyData(list, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
        {
            return false;
        }

        var line = $"{Convert.ToHexString(SHA256.HashData(file))}  {name}";
        return Encoding.UTF8.GetString(list).ReplaceLineEndings("\n").Split('\n').Contains(line);
    }
}

public enum UpdateStep { Idle, Loading, Installing, Failed }

/// <summary>Downloads, verifies and installs an update at the user's request.</summary>
/// <param name="setup">
/// Null if this copy cannot be updated automatically, in which case only the release page is offered.
/// </param>
/// <param name="key">Public key for verifying the signature.</param>
/// <param name="store">
/// Checks for updates and installs them itself. Null if the app was not installed from a store.
/// </param>
public sealed class UpdateInstall(IUpdateSetup? setup, string key, IAppStore? store = null)
{
    private int _running;

    public bool IsPossible => setup != null || store != null;

    public bool IsFromStore => store != null;

    /// <summary>Page for installing the update manually.</summary>
    public Uri Page => store?.Page ?? Homepage.Download;

    /// <summary>Progress text.</summary>
    public string Installs => Loc.T(setup?.Installs ?? "settings.UpdateInstalls");

    public UpdateStep Step { get; private set; }
    public bool IsBusy => Step is UpdateStep.Loading or UpdateStep.Installing;

    /// <summary>Error message.</summary>
    public string Message { get; private set; } = "";

    /// <summary>Raised on any thread.</summary>
    public event Action? Changed;

    /// <summary>Never throws. Ignored if an installation is already running.</summary>
    public async Task Install(Version version)
    {
        if (!IsPossible || Interlocked.Exchange(ref _running, 1) == 1) return;

        try
        {
            if (store != null)
            {
                Set(UpdateStep.Installing);
                End(await store.Install());
                return;
            }

            Set(UpdateStep.Loading);
            var name = setup!.GetFile(version);
            byte[] list, signature, file;

            try
            {
                // The large file last, because it is useless without the other two.
                list = await setup.Load(Homepage.GetFile(version, SignedSums.List));
                signature = await setup.Load(Homepage.GetFile(version, SignedSums.Signature));
                file = await setup.Load(Homepage.GetFile(version, name));
            }
            catch (Exception ex)
            {
                Set(UpdateStep.Failed, Loc.F("settings.UpdateNotLoaded", ex.Message));
                return;
            }

            if (!SignedSums.ContainsFile(name, file, list, signature, key))
            {
                Set(UpdateStep.Failed, Loc.T("settings.UpdateIsForeign"));
                return;
            }

            Set(UpdateStep.Installing);
            End(await setup.Install(file));
        }
        catch (Exception ex)
        {
            Set(UpdateStep.Failed, ex.Message);
        }
        finally
        {
            _running = 0;
        }
    }

    // Problem: see IUpdateSetup.Install.
    private void End(string problem) => Set(problem == "" ? UpdateStep.Idle : UpdateStep.Failed, problem);

    private void Set(UpdateStep step, string message = "")
    {
        (Step, Message) = (step, message);
        Journal.Note($"Update: {step}{(message == "" ? "" : $", {message}")}");
        Changed?.Invoke();
    }
}
