using System.Security.Cryptography;
using System.Text;
using AmdNr.Core;

namespace AmdNr.Core.Tests;

public class SumsSignatureTests
{
    private static (string pub, string sig, byte[] sums) Signed()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var sums = Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef *OpenNR-Installer.exe\n");
        return (Convert.ToBase64String(ec.ExportSubjectPublicKeyInfo()),
            Convert.ToBase64String(ec.SignData(sums, HashAlgorithmName.SHA256)), sums);
    }

    [Fact]
    public void SignedSumsVerify()
    {
        var (pub, sig, sums) = Signed();
        Assert.True(AppUpdater.VerifySums(sums, sig, pub));
    }

    [Fact]
    public void ChangedSumsOtherKeyOrJunkDoNot()
    {
        var (pub, sig, sums) = Signed();
        var changed = (byte[])sums.Clone();
        changed[0] ^= 1;
        Assert.False(AppUpdater.VerifySums(changed, sig, pub));
        Assert.False(AppUpdater.VerifySums(sums, sig, Signed().pub));
        Assert.False(AppUpdater.VerifySums(sums, "not base64!", pub));
        Assert.False(AppUpdater.VerifySums(sums, sig, AppUpdater.SumsKey));
    }
}
