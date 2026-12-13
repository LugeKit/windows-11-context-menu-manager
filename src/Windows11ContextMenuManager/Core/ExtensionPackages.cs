using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Avalonia.Platform;
using Windows.Management.Deployment;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.Core;

public sealed record InstalledExtensionPackage(string FullName, Version Version);

public static partial class ExtensionPackages
{
    private const int ErrorCancelled = 1223;
    private const int ErrorPackageNotFound = unchecked((int)0x80073CF1);
    private const uint ProcessQueryLimitedInformation = 0x1000;

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(
        uint dwDesiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle,
        int dwProcessId);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint hObject);

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int GetPackageFullName(
        nint hProcess,
        ref uint packageFullNameLength,
        char* packageFullName);

    public static Dictionary<string, InstalledExtensionPackage> GetInstalledPackages()
    {
        var knownNames = BuiltInExtensions.Catalog
            .Select(x => x.PackageName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var result = new Dictionary<string, InstalledExtensionPackage>(StringComparer.OrdinalIgnoreCase);
        var packageManager = new PackageManager();

        foreach (var package in FindPackages(packageManager))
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

            var existingPackages = await Task.Run(() => FindInstalledPackageFullNames(spec.PackageName));
            foreach (var packageFullName in existingPackages)
                await UninstallAsync(packageFullName);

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

    public static async Task<bool> UninstallAsync(string packageFullName)
    {
        if (!await Task.Run(() => IsPackageInstalled(packageFullName)))
            return false;

        await TerminatePackageProcessesAsync(packageFullName);

        var packageManager = new PackageManager();
        try
        {
            var result = await packageManager.RemovePackageAsync(packageFullName);
            if (result.ExtendedErrorCode is { } error)
            {
                if (IsPackageNotFound(error) || !await Task.Run(() => IsPackageInstalled(packageFullName)))
                    return false;

                ThrowIfFailed(result);
            }

            return true;
        }
        catch (Exception ex)
        {
            if (IsPackageNotFound(ex) || !await Task.Run(() => IsPackageInstalled(packageFullName)))
                return false;

            throw;
        }
    }

    private static IEnumerable<Windows.ApplicationModel.Package> FindPackages(PackageManager packageManager) =>
        Permissions.IsElevated
            ? packageManager.FindPackages()
            : packageManager.FindPackagesForUser("");

    private static string[] FindInstalledPackageFullNames(string packageName)
    {
        var packageManager = new PackageManager();
        return FindPackages(packageManager)
            .Where(package => string.Equals(package.Id.Name, packageName, StringComparison.OrdinalIgnoreCase))
            .Select(package => package.Id.FullName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool IsPackageInstalled(string packageFullName)
    {
        var packageManager = new PackageManager();
        var package = Permissions.IsElevated
            ? packageManager.FindPackage(packageFullName)
            : packageManager.FindPackageForUser("", packageFullName);
        return package is not null;
    }

    private static bool IsPackageNotFound(Exception? error) =>
        error is not null &&
        (error.HResult == ErrorPackageNotFound || IsPackageNotFound(error.InnerException));

    private static async Task TerminatePackageProcessesAsync(string packageFullName)
    {
        var targets = await Task.Run(() => FindPackageProcesses(packageFullName));
        if (targets.Count == 0)
            return;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            foreach (var process in targets)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(cts.Token);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or OperationCanceledException)
                {
                    // Process already exited or cannot be waited on; let RemovePackageAsync proceed.
                }
            }
        }
        finally
        {
            foreach (var process in targets)
                process.Dispose();
        }
    }

    private static List<Process> FindPackageProcesses(string packageFullName)
    {
        var matches = new List<Process>();
        foreach (var process in Process.GetProcesses())
        {
            if (string.Equals(GetProcessPackageFullName(process.Id), packageFullName, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(process);
            }
            else
            {
                process.Dispose();
            }
        }

        return matches;
    }

    private static unsafe string? GetProcessPackageFullName(int processId)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (handle == nint.Zero)
            return null;

        try
        {
            uint length = 256;
            char* buffer = stackalloc char[(int)length];
            if (GetPackageFullName(handle, ref length, buffer) != 0)
                return null;

            return new string(buffer);
        }
        finally
        {
            CloseHandle(handle);
        }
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
