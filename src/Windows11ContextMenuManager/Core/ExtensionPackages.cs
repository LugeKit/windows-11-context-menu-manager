using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Avalonia.Platform;
using Windows.Management.Deployment;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.Core;

public sealed record InstalledExtensionPackage(string FullName, Version Version);

public static class ExtensionPackages
{
    private const int ErrorCancelled = 1223;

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

            result[name] = new InstalledExtensionPackage(package.Id.FullName, version);
        }

        return result;
    }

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

            ThrowIfFailed(deploymentResult);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { /* ignore */ }
        }
    }

    public static async Task UninstallAsync(string packageFullName)
    {
        var packageManager = new PackageManager();
        ThrowIfFailed(await packageManager.RemovePackageAsync(packageFullName));
    }

    private static void ThrowIfFailed(DeploymentResult deploymentResult)
    {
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
        if (IsCertificateTrustedForMsix(cert))
            return;

        var cerPath = Path.Join(tempDir, "signing-cert.cer");
        await File.WriteAllBytesAsync(cerPath, cert.Export(X509ContentType.Cert));

        await TrustCertificateInLocalMachineAsync(cerPath);
    }

    private static X509Certificate2 ExtractSigningCertificate(string msixPath)
    {
        using var archive = ZipFile.OpenRead(msixPath);
        var signature = archive.GetEntry("AppxSignature.p7x")
            ?? throw new InvalidDataException("Missing MSIX signature.");
        using var stream = signature.Open();
        var bytes = new byte[signature.Length];
        stream.ReadExactly(bytes);
        if (!bytes.AsSpan().StartsWith("PKCX"u8))
            throw new InvalidDataException("Invalid MSIX signature header.");

        var cms = new SignedCms();
        cms.Decode(bytes.AsSpan(4));
        if (cms.SignerInfos.Count != 1 || cms.SignerInfos[0].Certificate is not { } signer)
            throw new InvalidDataException("Unable to identify the MSIX signer.");

        return signer;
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
