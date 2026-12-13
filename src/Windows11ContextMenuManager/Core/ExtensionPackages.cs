using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Avalonia.Platform;
using Windows.Management.Deployment;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.Core;

public sealed record InstalledExtensionPackage(
    string PackageName,
    string FullName,
    string FamilyName,
    Version Version,
    string InstallPath,
    string LogoPath);

public static partial class ExtensionPackages
{
    private const int ErrorCancelled = 1223;
    private const uint X509AsnEncoding = 0x00000001;
    private const uint Pkcs7AsnEncoding = 0x00010000;
    private const uint CertQueryObjectBlob = 2;
    private const uint CertQueryContentFlagPkcs7Signed = 1u << 8;
    private const uint CertQueryFormatFlagBinary = 1u << 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct CryptoApiBlob
    {
        public uint CbData;
        public nint PbData;
    }

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptQueryObject(
        uint dwObjectType,
        in CryptoApiBlob pvObject,
        uint dwExpectedContentTypeFlags,
        uint dwExpectedFormatTypeFlags,
        uint dwFlags,
        out uint pdwMsgAndCertEncodingType,
        out uint pdwContentType,
        out uint pdwFormatType,
        out nint phCertStore,
        out nint phMsg,
        out nint ppvContext);

    [LibraryImport("crypt32.dll")]
    private static partial nint CertEnumCertificatesInStore(nint hCertStore, nint pPrevCertContext);

    [LibraryImport("crypt32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CertCloseStore(nint hCertStore, uint dwFlags);

    [LibraryImport("crypt32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptMsgClose(nint hCryptMsg);

    public static Dictionary<string, InstalledExtensionPackage> GetInstalledPackages()
    {
        var knownNames = BuiltInExtensions.Catalog
            .Select(x => x.PackageName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var result = new Dictionary<string, InstalledExtensionPackage>(StringComparer.OrdinalIgnoreCase);
        var packageManager = new PackageManager();
        var packages = Permissions.IsElevated
            ? packageManager.FindPackages()
            : packageManager.FindPackagesForUser("");

        foreach (var package in packages)
        {
            var name = package.Id.Name;
            if (!knownNames.Contains(name))
                continue;

            var ver = package.Id.Version;
            var version = new Version(ver.Major, ver.Minor, ver.Build, ver.Revision);
            if (result.TryGetValue(name, out var existing) && existing.Version >= version)
                continue;

            var installPath = string.Empty;
            try { installPath = package.InstalledLocation.Path; } catch { /* ignore */ }

            var logoPath = string.Empty;
            try { logoPath = package.Logo.LocalPath; } catch { /* ignore */ }

            result[name] = new InstalledExtensionPackage(
                name,
                package.Id.FullName,
                package.Id.FamilyName,
                version,
                installPath,
                logoPath);
        }

        return result;
    }

    public static bool HasBundledPackage(BuiltInExtensionSpec spec) =>
        AssetLoader.Exists(spec.PackageAssetUri);

    public static async Task InstallAsync(BuiltInExtensionSpec spec)
    {
        if (!AssetLoader.Exists(spec.PackageAssetUri))
            throw new FileNotFoundException($"Bundled package for '{spec.DisplayName}' was not found. Run scripts/build-extensions.ps1 first.");

        var tempDir = Path.Join(Path.GetTempPath(), $"w11cmm-ext-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var msixPath = Path.Join(tempDir, $"{spec.Id}.msix");
            await using (var assetStream = AssetLoader.Open(spec.PackageAssetUri))
            await using (var fileStream = File.Create(msixPath))
            {
                await assetStream.CopyToAsync(fileStream);
            }

            await EnsurePackageCertificateTrustedAsync(msixPath, tempDir);

            var packageManager = new PackageManager();
            var deploymentResult = await packageManager.AddPackageAsync(
                new Uri(msixPath),
                null,
                DeploymentOptions.ForceApplicationShutdown);

            if (deploymentResult.ExtendedErrorCode is { } error)
            {
                var detail = string.IsNullOrWhiteSpace(deploymentResult.ErrorText)
                    ? error.Message
                    : deploymentResult.ErrorText;
                throw new InvalidOperationException(detail, error);
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { /* ignore */ }
        }
    }

    public static async Task UninstallAsync(string packageFullName)
    {
        var packageManager = new PackageManager();
        var deploymentResult = await packageManager.RemovePackageAsync(packageFullName);

        if (deploymentResult.ExtendedErrorCode is { } error)
        {
            var detail = string.IsNullOrWhiteSpace(deploymentResult.ErrorText)
                ? error.Message
                : deploymentResult.ErrorText;
            throw new InvalidOperationException(detail, error);
        }
    }

    private static async Task EnsurePackageCertificateTrustedAsync(string msixPath, string tempDir)
    {
        using var cert = ExtractSigningCertificate(msixPath);
        if (cert is null || IsCertificateTrustedForMsix(cert))
            return;

        var cerPath = Path.Join(tempDir, "signing-cert.cer");
        await File.WriteAllBytesAsync(cerPath, cert.Export(X509ContentType.Cert));

        await TrustCertificateInLocalMachineAsync(cerPath);
    }

    private static unsafe X509Certificate2? ExtractSigningCertificate(string msixPath)
    {
        using var archive = ZipFile.OpenRead(msixPath);
        var signatureEntry = archive.GetEntry("AppxSignature.p7x");
        if (signatureEntry is null)
            return null;

        byte[] rawBytes;
        using (var entryStream = signatureEntry.Open())
        using (var ms = new MemoryStream())
        {
            entryStream.CopyTo(ms);
            rawBytes = ms.ToArray();
        }

        // AppxSignature.p7x starts with the 4-byte magic header "PKCX" followed by DER-encoded PKCS#7 SignedData.
        if (rawBytes.Length <= 4 ||
            rawBytes[0] != (byte)'P' ||
            rawBytes[1] != (byte)'K' ||
            rawBytes[2] != (byte)'C' ||
            rawBytes[3] != (byte)'X')
        {
            return null;
        }

        var pkcs7Bytes = rawBytes.AsSpan(4);
        fixed (byte* ptr = pkcs7Bytes)
        {
            var blob = new CryptoApiBlob
            {
                CbData = (uint)pkcs7Bytes.Length,
                PbData = (nint)ptr
            };

            var ok = CryptQueryObject(
                CertQueryObjectBlob,
                in blob,
                CertQueryContentFlagPkcs7Signed,
                CertQueryFormatFlagBinary,
                0,
                out _,
                out _,
                out _,
                out var hStore,
                out var hMsg,
                out _);

            if (!ok || hStore == nint.Zero)
                return null;

            try
            {
                var certs = new List<X509Certificate2>();
                var certContext = nint.Zero;
                while ((certContext = CertEnumCertificatesInStore(hStore, certContext)) != nint.Zero)
                    certs.Add(new X509Certificate2(certContext));

                if (certs.Count == 0)
                    return null;

                var selected = certs.FirstOrDefault(IsLeafCodeSigningCert) ?? certs[0];
                foreach (var c in certs)
                {
                    if (!ReferenceEquals(c, selected))
                        c.Dispose();
                }

                return selected;
            }
            finally
            {
                if (hMsg != nint.Zero)
                    CryptMsgClose(hMsg);
                CertCloseStore(hStore, 0);
            }
        }
    }

    private static bool IsLeafCodeSigningCert(X509Certificate2 cert)
    {
        var isCa = cert.Extensions
            .OfType<X509BasicConstraintsExtension>()
            .Any(ext => ext.CertificateAuthority);
        if (isCa)
            return false;

        return cert.Extensions
            .OfType<X509EnhancedKeyUsageExtension>()
            .Any(ext => ext.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>()
                .Any(oid => oid.Value == "1.3.6.1.5.5.7.3.3"));
    }

    private static bool IsCertificateTrustedForMsix(X509Certificate2 cert)
    {
        if (ContainsThumbprint(StoreName.TrustedPeople, StoreLocation.LocalMachine, cert.Thumbprint) ||
            ContainsThumbprint(StoreName.Root, StoreLocation.LocalMachine, cert.Thumbprint))
        {
            return true;
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        return chain.Build(cert);
    }

    private static bool ContainsThumbprint(StoreName storeName, StoreLocation location, string thumbprint)
    {
        try
        {
            using var store = new X509Store(storeName, location);
            store.Open(OpenFlags.ReadOnly);
            var matches = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, false);
            return matches.Count > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static async Task TrustCertificateInLocalMachineAsync(string cerPath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "certutil.exe",
            Arguments = $"-addstore TrustedPeople \"{cerPath}\"",
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };

        if (!Permissions.IsElevated)
            psi.Verb = "runas";

        try
        {
            using var process = Process.Start(psi)
                ?? throw new InvalidOperationException("Failed to start certificate trust utility.");
            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Failed to trust signing certificate (exit code {process.ExitCode}).");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            throw new OperationCanceledException("Administrator approval is required to trust the local signing certificate.", ex);
        }
    }
}
