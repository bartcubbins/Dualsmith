// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Updates are only installed with a valid signature.</summary>
public sealed class UpdateInstallTests : IUpdateSetup, IDisposable
{
    private static readonly byte[] App = "the new app"u8.ToArray();
    private readonly ECDsa _author = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly Dictionary<string, byte[]> _release = [];
    private readonly List<byte[]> _installed = [];

    public UpdateInstallTests() => Publish("setup-1.2.0", App, _author);

    private void Publish(string name, byte[] file, ECDsa author)
    {
        var list =
            Encoding.UTF8.GetBytes(
                $"{new string('0', 64)}  other\n{Convert.ToHexString(SHA256.HashData(file))}  {name}\n");
        _release["setup-1.2.0"] = file;
        _release[SignedSums.List] = list;
        _release[SignedSums.Signature] = author.SignData(
            list, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }

    string IUpdateSetup.GetFile(Version version) => $"setup-{version}";

    Task<byte[]> IUpdateSetup.Load(Uri address) =>
        _release.TryGetValue(address.Segments[^1], out var file)
            ? Task.FromResult(file)
            : throw new HttpRequestException("404");

    Task<string> IUpdateSetup.Install(byte[] file)
    {
        _installed.Add(file);
        return Task.FromResult("refused");
    }

    public void Dispose() => _author.Dispose();

    private async Task<(UpdateStep Step, string Message, List<UpdateStep> Steps)> Install()
    {
        var update = new UpdateInstall(this, _author.ExportSubjectPublicKeyInfoPem());
        var steps = new List<UpdateStep>();
        update.Changed += () => steps.Add(update.Step);
        await update.Install(new(1, 2, 0));

        return (update.Step, update.Message, steps);
    }

    [Fact]
    public async Task InstallsSignedFile()
    {
        var (_, message, steps) = await Install();
        Assert.Equal(App, Assert.Single(_installed));
        // The installer has finished without closing the app.
        Assert.Equal([UpdateStep.Loading, UpdateStep.Installing, UpdateStep.Failed], steps);
        Assert.Equal("refused", message);
    }

    [Fact]
    public async Task RejectsUnsignedFile()
    {
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Action[] tricks =
        [
            () => _release["setup-1.2.0"] = "another app"u8.ToArray(),
            () => _release[SignedSums.List] = [.. _release[SignedSums.List], (byte)'\n'],
            () => _release[SignedSums.Signature] = [],
            () => Publish("setup-1.2.0", App, stranger),
            () => Publish("setup-1.1.0", App, _author) // an old version with a new file name
        ];

        foreach (var trick in tricks)
        {
            Publish("setup-1.2.0", App, _author);
            trick();
            Assert.Equal(
                (UpdateStep.Failed, Loc.T("settings.UpdateIsForeign")),
                ((await Install()).Step, (await Install()).Message));
        }

        Assert.Empty(_installed);
    }

    [Fact]
    public async Task RequiresSignature()
    {
        _release.Remove(SignedSums.Signature);
        Assert.Equal(Loc.F("settings.UpdateNotLoaded", "404"), (await Install()).Message);
        Assert.Empty(_installed);
    }

    [Fact]
    public void PublicKeyIsValid()
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(SignedSums.Key);
        Assert.Equal(256, key.KeySize);
        Assert.False(SignedSums.ContainsFile("a", [], [], [], SignedSums.Key));
    }

    [Fact]
    public async Task InstallsOrOpensDownload()
    {
        var updates = new Updates(
            new AppSettings(),
            () => { },
            new(1, 0, 0),
            () => Task.FromResult<AppRelease[]>([new(new(1, 2, 0), "")]),
            () => DateTime.UtcNow);
        await updates.FetchReleases();
        var install = new UpdateInstall(this, _author.ExportSubjectPublicKeyInfoPem());
        var page = new UpdatesViewModel(updates, install, work => work());
        Assert.Equal((true, Loc.T("settings.UpdateNow")), (page.CanInstall, page.Action));

        await install.Install(new(1, 2, 0));
        Assert.Equal((false, Loc.T("settings.OpenTheDownload"), "refused"), (page.CanInstall, page.Action, page.More));
        Assert.False(new UpdatesViewModel(updates, new UpdateInstall(null, ""), work => work()).CanInstall);
    }
}
