//
// UpdateChecker.cs
// User-initiated, SHA-256-verified GitHub Releases update checker for KeyKeyPreferences.exe.
// - Never runs on startup or in the background; executes strictly when explicitly requested by the user.
// - Enforces strict HTTPS + GitHub host allowlist on initial URLs and every manual redirect hop.
// - Verifies every downloaded KeyKeyWin-Setup-X.Y.Z.exe against SHA256SUMS.txt (and GitHub API digest
//   when present) inside an ACL-protected per-user %LOCALAPPDATA%\KeyKeyWin\Updates\stage-<guid> folder.
//

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace KeyKeyPreferences
{
    internal enum UpdateCheckStatus
    {
        UpToDate = 0,
        UpdateAvailable = 1,
        Error = 2
    }

    internal sealed class UpdateCheckResult
    {
        public UpdateCheckStatus Status { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string ReleasePageUrl { get; set; }
        public string SetupAssetName { get; set; }
        public string SetupDownloadUrl { get; set; }
        public long SetupAssetSize { get; set; }
        public string SetupApiSha256Digest { get; set; }
        public string Sha256SumsDownloadUrl { get; set; }
        public string ErrorMessage { get; set; }
    }

    internal sealed class UpdateDownloadProgress
    {
        public long BytesReceived { get; set; }
        public long TotalBytes { get; set; }
        public bool VerifyingHash { get; set; }
    }

    internal sealed class VerifiedInstallerResult
    {
        public string InstallerPath { get; set; }
        public string StageDirectory { get; set; }
        public string VerifiedSha256Hex { get; set; }
        public long FileBytes { get; set; }
    }

    internal sealed class UpdateHttpResponse
    {
        public int StatusCode { get; set; }
        public string LocationHeader { get; set; }
        public byte[] BodyBytes { get; set; }
    }

    internal interface IUpdateHttpTransport
    {
        Task<byte[]> GetBytesAsync(Uri uri, string acceptHeader, long maxBytes, CancellationToken ct);
        Task<long> DownloadToStreamAsync(
            Uri uri,
            Stream destination,
            long maxBytes,
            long expectedTotalBytes,
            IProgress<UpdateDownloadProgress> progress,
            CancellationToken ct);
    }

    [DataContract]
    internal sealed class GitHubReleaseDto
    {
        [DataMember(Name = "tag_name")]
        public string TagName { get; set; }

        [DataMember(Name = "html_url")]
        public string HtmlUrl { get; set; }

        [DataMember(Name = "draft")]
        public bool Draft { get; set; }

        [DataMember(Name = "prerelease")]
        public bool Prerelease { get; set; }

        [DataMember(Name = "published_at")]
        public string PublishedAt { get; set; }

        [DataMember(Name = "assets")]
        public GitHubReleaseAssetDto[] Assets { get; set; }
    }

    [DataContract]
    internal sealed class GitHubReleaseAssetDto
    {
        [DataMember(Name = "name")]
        public string Name { get; set; }

        [DataMember(Name = "browser_download_url")]
        public string BrowserDownloadUrl { get; set; }

        [DataMember(Name = "size")]
        public long Size { get; set; }

        [DataMember(Name = "digest")]
        public string Digest { get; set; }
    }

    internal static class UpdateChecker
    {
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/keithligh/KeyKeyWin/releases/latest";
        public const string ReleasesFallbackWebUrl = "https://github.com/keithligh/KeyKeyWin/releases";
        public const string Sha256SumsAssetName = "SHA256SUMS.txt";

        public const long MaxMetadataBytes = 1024L * 1024L;          // 1 MiB cap for API JSON and SHA256SUMS.txt
        public const long MaxInstallerBytes = 128L * 1024L * 1024L;  // 128 MiB cap for Setup .exe (~14 MiB typical)
        public const long MinProductionInstallerBytes = 64L * 1024L; // 64 KiB floor excluding truncated stubs
        public const int MaxRedirectHops = 5;
        public static readonly TimeSpan StaleStageMaxAge = TimeSpan.FromHours(24);

        private static readonly Regex SafeSetupNameRegex = new Regex(
            @"^KeyKeyWin-Setup-[0-9]+\.[0-9]+\.[0-9]+\.exe$",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex Hex64Regex = new Regex(
            @"^[0-9a-fA-F]{64}$",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        [StructLayout(LayoutKind.Sequential)]
        private struct SECURITY_ATTRIBUTES
        {
            public int nLength;
            public IntPtr lpSecurityDescriptor;
            public int bInheritHandle;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern bool CreateDirectoryW(string lpPathName, ref SECURITY_ATTRIBUTES lpSecurityAttributes);

        // Marks this self-maintained build apart from the upstream release. Appended to
        // user-visible version text only; SemVer comparison, the User-Agent, and installer
        // asset names keep the bare GetCurrentVersion() value.
        // U+00A9 rather than U+24D2, which Microsoft JhengHei UI lacks (GDI fallback garbles CJK layout).
        public const string ForkVersionMarker = " \u00A9";

        public static string ToDisplayVersion(string version)
        {
            return string.IsNullOrEmpty(version) ? version : version + ForkVersionMarker;
        }

        public static string GetDisplayVersion()
        {
            return ToDisplayVersion(GetCurrentVersion());
        }

        public static string GetCurrentVersion()
        {
            Version v = typeof(UpdateChecker).Assembly.GetName().Version;
            if (v == null)
            {
                return "0.0.0";
            }
            int major = Math.Max(0, v.Major);
            int minor = Math.Max(0, v.Minor);
            int build = Math.Max(0, v.Build);
            return major.ToString(CultureInfo.InvariantCulture) + "." +
                   minor.ToString(CultureInfo.InvariantCulture) + "." +
                   build.ToString(CultureInfo.InvariantCulture);
        }

        public static bool TryParseStableSemVer(string raw, out int major, out int minor, out int patch, out string normalized)
        {
            major = 0;
            minor = 0;
            patch = 0;
            normalized = "";
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }
            string s = raw.Trim();
            if (s.Length > 1 && (s[0] == 'v' || s[0] == 'V'))
            {
                s = s.Substring(1);
            }
            // Reject prerelease suffixes (-alpha, -rc.1) or build metadata (+) for stable auto-updates.
            if (s.IndexOf('-') >= 0 || s.IndexOf('+') >= 0)
            {
                return false;
            }
            string[] parts = s.Split('.');
            if (parts.Length != 3)
            {
                return false;
            }
            if (!TryParseNonNegativeDigits(parts[0], out major) ||
                !TryParseNonNegativeDigits(parts[1], out minor) ||
                !TryParseNonNegativeDigits(parts[2], out patch))
            {
                return false;
            }
            normalized = major.ToString(CultureInfo.InvariantCulture) + "." +
                         minor.ToString(CultureInfo.InvariantCulture) + "." +
                         patch.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        private static bool TryParseNonNegativeDigits(string token, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(token) || token.Length > 9)
            {
                return false;
            }
            for (int i = 0; i < token.Length; ++i)
            {
                if (token[i] < '0' || token[i] > '9')
                {
                    return false;
                }
            }
            return int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0;
        }

        public static int CompareSemVer(string leftRaw, string rightRaw)
        {
            int lMaj, lMin, lPat, rMaj, rMin, rPat;
            string lNorm, rNorm;
            if (!TryParseStableSemVer(leftRaw, out lMaj, out lMin, out lPat, out lNorm))
            {
                throw new FormatException("Invalid semantic version: " + (leftRaw ?? "<null>"));
            }
            if (!TryParseStableSemVer(rightRaw, out rMaj, out rMin, out rPat, out rNorm))
            {
                throw new FormatException("Invalid semantic version: " + (rightRaw ?? "<null>"));
            }
            if (lMaj != rMaj) return lMaj.CompareTo(rMaj);
            if (lMin != rMin) return lMin.CompareTo(rMin);
            return lPat.CompareTo(rPat);
        }

        public static bool IsTrustedGitHubDownloadUri(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri)
            {
                return false;
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                return false;
            }
            string host = (uri.Host ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(host))
            {
                return false;
            }
            if (host == "api.github.com" ||
                host == "github.com" ||
                host == "objects.githubusercontent.com" ||
                host == "release-assets.githubusercontent.com" ||
                host == "raw.githubusercontent.com")
            {
                return true;
            }
            if (host.EndsWith(".githubusercontent.com", StringComparison.Ordinal))
            {
                string prefix = host.Substring(0, host.Length - ".githubusercontent.com".Length);
                if (!string.IsNullOrEmpty(prefix) &&
                    prefix[0] != '.' &&
                    prefix[prefix.Length - 1] != '.')
                {
                    for (int i = 0; i < prefix.Length; ++i)
                    {
                        char c = prefix[i];
                        bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '.';
                        if (!ok) return false;
                    }
                    return true;
                }
            }
            return false;
        }

        public static bool IsTrustedGitHubHtmlReleaseUri(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri)
            {
                return false;
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                return false;
            }
            string host = (uri.Host ?? "").Trim().ToLowerInvariant();
            if (host != "github.com")
            {
                return false;
            }
            string path = uri.AbsolutePath ?? "";
            return string.Equals(path, "/keithligh/KeyKeyWin/releases", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("/keithligh/KeyKeyWin/releases/", StringComparison.OrdinalIgnoreCase);
        }

        public static Uri ValidateTrustedGitHubDownloadUri(string rawUrl)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out uri))
            {
                throw new SecurityException("Invalid update URL: " + (rawUrl ?? "<empty>"));
            }
            if (!IsTrustedGitHubDownloadUri(uri))
            {
                throw new SecurityException("Blocked untrusted update download host or scheme: " + uri.GetLeftPart(UriPartial.Authority));
            }
            return uri;
        }

        public static bool TryParseSha256SumForFile(string shaSumsContent, string expectedFileName, out string sha256LowerHex)
        {
            sha256LowerHex = "";
            if (string.IsNullOrWhiteSpace(shaSumsContent) || string.IsNullOrWhiteSpace(expectedFileName))
            {
                return false;
            }
            using (var reader = new StringReader(shaSumsContent))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string trimmed = line.Trim().TrimStart('\uFEFF').Trim();
                    if (trimmed.Length < 66)
                    {
                        continue;
                    }
                    int sep = -1;
                    for (int i = 0; i < trimmed.Length; ++i)
                    {
                        if (trimmed[i] == ' ' || trimmed[i] == '\t')
                        {
                            sep = i;
                            break;
                        }
                    }
                    if (sep != 64)
                    {
                        continue;
                    }
                    string hashPart = trimmed.Substring(0, 64);
                    if (!Hex64Regex.IsMatch(hashPart))
                    {
                        continue;
                    }
                    string namePart = trimmed.Substring(sep).Trim();
                    if (namePart.StartsWith("*", StringComparison.Ordinal))
                    {
                        namePart = namePart.Substring(1).Trim();
                    }
                    if (string.Equals(namePart, expectedFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        sha256LowerHex = hashPart.ToLowerInvariant();
                        return true;
                    }
                }
            }
            return false;
        }

        public static bool TryParseGitHubSha256Digest(string rawDigest, out string sha256LowerHex)
        {
            sha256LowerHex = "";
            if (string.IsNullOrWhiteSpace(rawDigest))
            {
                return false;
            }
            string s = rawDigest.Trim();
            const string prefix = "sha256:";
            if (!s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string hex = s.Substring(prefix.Length).Trim();
            if (!Hex64Regex.IsMatch(hex))
            {
                return false;
            }
            sha256LowerHex = hex.ToLowerInvariant();
            return true;
        }

        public static bool ConstantTimeHexEquals(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right) || left.Length != right.Length)
            {
                return false;
            }
            int diff = 0;
            for (int i = 0; i < left.Length; ++i)
            {
                diff |= (char.ToLowerInvariant(left[i]) ^ char.ToLowerInvariant(right[i]));
            }
            return diff == 0;
        }

        public static DirectorySecurity BuildCurrentUserAndAdminsDirectorySecurity()
        {
            var sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(true, false);
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            sec.AddAccessRule(new FileSystemAccessRule(
                admins,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(
                system,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                if (id != null && id.User != null &&
                    !id.User.Equals(admins) && !id.User.Equals(system))
                {
                    sec.AddAccessRule(new FileSystemAccessRule(
                        id.User,
                        FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                        PropagationFlags.None,
                        AccessControlType.Allow));
                }
            }
            return sec;
        }

        public static void CreateNewDirectoryWithSecurity(string dirPath, DirectorySecurity security)
        {
            if (string.IsNullOrWhiteSpace(dirPath))
            {
                throw new ArgumentException("Directory path must not be empty.", "dirPath");
            }
            if (security == null)
            {
                throw new ArgumentNullException("security");
            }
            byte[] sdBytes = security.GetSecurityDescriptorBinaryForm();
            IntPtr pSd = Marshal.AllocHGlobal(sdBytes.Length);
            try
            {
                Marshal.Copy(sdBytes, 0, pSd, sdBytes.Length);
                var sa = new SECURITY_ATTRIBUTES
                {
                    nLength = Marshal.SizeOf(typeof(SECURITY_ATTRIBUTES)),
                    lpSecurityDescriptor = pSd,
                    bInheritHandle = 0
                };
                if (!CreateDirectoryW(dirPath, ref sa))
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException("CreateDirectoryW failed for '" + dirPath + "' (Win32 " + err + ").");
                }
            }
            finally
            {
                Marshal.FreeHGlobal(pSd);
            }

            if ((File.GetAttributes(dirPath) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Newly created staging directory is unexpectedly a reparse point: " + dirPath);
            }
        }

        public static string GetDefaultUpdatesRoot()
        {
            return Path.Combine(WinFormsDpiHelper.ResolveCanonicalLocalAppData(), "KeyKeyWin", "Updates");
        }

        public static void SweepStaleStageDirectories(string updatesRoot, TimeSpan maxAge)
        {
            if (string.IsNullOrWhiteSpace(updatesRoot) || !Directory.Exists(updatesRoot))
            {
                return;
            }
            try
            {
                if ((File.GetAttributes(updatesRoot) & FileAttributes.ReparsePoint) != 0)
                {
                    return;
                }
                DateTime cutoffUtc = DateTime.UtcNow - maxAge;
                foreach (string dir in Directory.GetDirectories(updatesRoot, "stage-*"))
                {
                    try
                    {
                        var info = new DirectoryInfo(dir);
                        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }
                        if (info.LastWriteTimeUtc <= cutoffUtc && info.CreationTimeUtc <= cutoffUtc)
                        {
                            Directory.Delete(dir, true);
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        public static string CreateSecureStageDirectory(string updatesRoot)
        {
            if (string.IsNullOrWhiteSpace(updatesRoot))
            {
                updatesRoot = GetDefaultUpdatesRoot();
            }
            string fullRoot = Path.GetFullPath(updatesRoot);
            Directory.CreateDirectory(fullRoot);
            if ((File.GetAttributes(fullRoot) & FileAttributes.ReparsePoint) != 0)
            {
                throw new SecurityException("Update staging root must not be a reparse point: " + fullRoot);
            }
            string stageDir = Path.Combine(fullRoot, "stage-" + Guid.NewGuid().ToString("N"));
            CreateNewDirectoryWithSecurity(stageDir, BuildCurrentUserAndAdminsDirectorySecurity());
            return stageDir;
        }

        private static GitHubReleaseDto DeserializeReleaseJson(byte[] jsonBytes)
        {
            if (jsonBytes == null || jsonBytes.Length == 0)
            {
                throw new InvalidDataException("GitHub Releases API returned an empty response.");
            }
            var serializer = new DataContractJsonSerializer(typeof(GitHubReleaseDto));
            using (var ms = new MemoryStream(jsonBytes, false))
            {
                return serializer.ReadObject(ms) as GitHubReleaseDto;
            }
        }

        public static Task<UpdateCheckResult> CheckLatestReleaseAsync(CancellationToken ct)
        {
            return CheckLatestReleaseAsync(GetCurrentVersion(), new DefaultHttpsUpdateTransport(), ct);
        }

        public static async Task<UpdateCheckResult> CheckLatestReleaseAsync(
            string currentVersion,
            IUpdateHttpTransport transport,
            CancellationToken ct)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            string curVer = string.IsNullOrWhiteSpace(currentVersion) ? GetCurrentVersion() : currentVersion.Trim();
            try
            {
                Uri apiUri = ValidateTrustedGitHubDownloadUri(LatestReleaseApiUrl);
                byte[] jsonBytes = await transport.GetBytesAsync(
                    apiUri,
                    "application/vnd.github+json",
                    MaxMetadataBytes,
                    ct).ConfigureAwait(false);

                GitHubReleaseDto dto = DeserializeReleaseJson(jsonBytes);
                if (dto == null || string.IsNullOrWhiteSpace(dto.TagName))
                {
                    return new UpdateCheckResult
                    {
                        Status = UpdateCheckStatus.Error,
                        CurrentVersion = curVer,
                        ReleasePageUrl = ReleasesFallbackWebUrl,
                        ErrorMessage = "Release metadata was missing tag_name."
                    };
                }

                if (dto.Draft || dto.Prerelease)
                {
                    return new UpdateCheckResult
                    {
                        Status = UpdateCheckStatus.UpToDate,
                        CurrentVersion = curVer,
                        LatestVersion = curVer,
                        ReleasePageUrl = ReleasesFallbackWebUrl
                    };
                }

                int rMaj, rMin, rPat;
                string remoteVersion;
                if (!TryParseStableSemVer(dto.TagName, out rMaj, out rMin, out rPat, out remoteVersion))
                {
                    return new UpdateCheckResult
                    {
                        Status = UpdateCheckStatus.Error,
                        CurrentVersion = curVer,
                        ReleasePageUrl = ReleasesFallbackWebUrl,
                        ErrorMessage = "Unsupported release version tag: " + dto.TagName
                    };
                }

                string safeReleasePage = ReleasesFallbackWebUrl;
                Uri htmlUri;
                if (!string.IsNullOrWhiteSpace(dto.HtmlUrl) &&
                    Uri.TryCreate(dto.HtmlUrl.Trim(), UriKind.Absolute, out htmlUri) &&
                    IsTrustedGitHubHtmlReleaseUri(htmlUri))
                {
                    safeReleasePage = htmlUri.AbsoluteUri;
                }

                if (CompareSemVer(remoteVersion, curVer) <= 0)
                {
                    return new UpdateCheckResult
                    {
                        Status = UpdateCheckStatus.UpToDate,
                        CurrentVersion = curVer,
                        LatestVersion = remoteVersion,
                        ReleasePageUrl = safeReleasePage
                    };
                }

                string expectedSetupName = "KeyKeyWin-Setup-" + remoteVersion + ".exe";
                if (!SafeSetupNameRegex.IsMatch(expectedSetupName))
                {
                    return new UpdateCheckResult
                    {
                        Status = UpdateCheckStatus.Error,
                        CurrentVersion = curVer,
                        LatestVersion = remoteVersion,
                        ReleasePageUrl = safeReleasePage,
                        ErrorMessage = "Unexpected installer filename for version " + remoteVersion
                    };
                }

                GitHubReleaseAssetDto setupAsset = null;
                GitHubReleaseAssetDto sumsAsset = null;
                if (dto.Assets != null)
                {
                    for (int i = 0; i < dto.Assets.Length; ++i)
                    {
                        GitHubReleaseAssetDto a = dto.Assets[i];
                        if (a == null || string.IsNullOrWhiteSpace(a.Name)) continue;
                        if (string.Equals(a.Name, expectedSetupName, StringComparison.Ordinal))
                        {
                            setupAsset = a;
                        }
                        else if (string.Equals(a.Name, Sha256SumsAssetName, StringComparison.Ordinal))
                        {
                            sumsAsset = a;
                        }
                    }
                }

                if (setupAsset == null || sumsAsset == null)
                {
                    return new UpdateCheckResult
                    {
                        Status = UpdateCheckStatus.Error,
                        CurrentVersion = curVer,
                        LatestVersion = remoteVersion,
                        ReleasePageUrl = safeReleasePage,
                        ErrorMessage = "Release v" + remoteVersion + " is missing verified installer or SHA256SUMS.txt assets."
                    };
                }

                if (setupAsset.Size <= 0 || setupAsset.Size > MaxInstallerBytes)
                {
                    return new UpdateCheckResult
                    {
                        Status = UpdateCheckStatus.Error,
                        CurrentVersion = curVer,
                        LatestVersion = remoteVersion,
                        ReleasePageUrl = safeReleasePage,
                        ErrorMessage = "Installer asset size is outside safe bounds (" + setupAsset.Size + " bytes)."
                    };
                }

                Uri setupUri = ValidateTrustedGitHubDownloadUri(setupAsset.BrowserDownloadUrl);
                Uri sumsUri = ValidateTrustedGitHubDownloadUri(sumsAsset.BrowserDownloadUrl);

                string apiDigestHex = "";
                if (!string.IsNullOrWhiteSpace(setupAsset.Digest))
                {
                    if (!TryParseGitHubSha256Digest(setupAsset.Digest, out apiDigestHex))
                    {
                        return new UpdateCheckResult
                        {
                            Status = UpdateCheckStatus.Error,
                            CurrentVersion = curVer,
                            LatestVersion = remoteVersion,
                            ReleasePageUrl = safeReleasePage,
                            ErrorMessage = "GitHub asset digest format was unrecognized."
                        };
                    }
                }

                return new UpdateCheckResult
                {
                    Status = UpdateCheckStatus.UpdateAvailable,
                    CurrentVersion = curVer,
                    LatestVersion = remoteVersion,
                    ReleasePageUrl = safeReleasePage,
                    SetupAssetName = expectedSetupName,
                    SetupDownloadUrl = setupUri.AbsoluteUri,
                    SetupAssetSize = setupAsset.Size,
                    SetupApiSha256Digest = apiDigestHex,
                    Sha256SumsDownloadUrl = sumsUri.AbsoluteUri
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult
                {
                    Status = UpdateCheckStatus.Error,
                    CurrentVersion = curVer,
                    ReleasePageUrl = ReleasesFallbackWebUrl,
                    ErrorMessage = ex.Message
                };
            }
        }

        public static Task<VerifiedInstallerResult> DownloadAndVerifyInstallerAsync(
            UpdateCheckResult updateInfo,
            IProgress<UpdateDownloadProgress> progress,
            CancellationToken ct)
        {
            return DownloadAndVerifyInstallerAsync(
                updateInfo,
                new DefaultHttpsUpdateTransport(),
                null,
                MinProductionInstallerBytes,
                progress,
                ct);
        }

        public static async Task<VerifiedInstallerResult> DownloadAndVerifyInstallerAsync(
            UpdateCheckResult updateInfo,
            IUpdateHttpTransport transport,
            string updatesRootOverride,
            long minInstallerBytes,
            IProgress<UpdateDownloadProgress> progress,
            CancellationToken ct)
        {
            if (updateInfo == null || updateInfo.Status != UpdateCheckStatus.UpdateAvailable)
            {
                throw new InvalidOperationException("No verified update metadata is available to download.");
            }
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            if (string.IsNullOrWhiteSpace(updateInfo.SetupAssetName) || !SafeSetupNameRegex.IsMatch(updateInfo.SetupAssetName))
            {
                throw new SecurityException("Blocked unsafe setup asset filename: " + (updateInfo.SetupAssetName ?? "<empty>"));
            }
            if (updateInfo.SetupAssetSize <= 0 || updateInfo.SetupAssetSize > MaxInstallerBytes)
            {
                throw new SecurityException("Setup asset size exceeds allowed safety bounds.");
            }

            Uri sumsUri = ValidateTrustedGitHubDownloadUri(updateInfo.Sha256SumsDownloadUrl);
            Uri setupUri = ValidateTrustedGitHubDownloadUri(updateInfo.SetupDownloadUrl);

            // 1. Download and parse SHA256SUMS.txt first (fail closed before writing any .exe).
            ct.ThrowIfCancellationRequested();
            byte[] sumsBytes;
            try
            {
                sumsBytes = await transport.GetBytesAsync(
                    sumsUri,
                    "text/plain, application/octet-stream",
                    MaxMetadataBytes,
                    ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested &&
                    (ex is OperationCanceledException || ex is ObjectDisposedException || ex is IOException || ex is WebException))
                {
                    throw new OperationCanceledException("Update download canceled.", ex, ct);
                }
                throw;
            }
            ct.ThrowIfCancellationRequested();
            string sumsText = Encoding.UTF8.GetString(sumsBytes);
            string expectedSha256;
            if (!TryParseSha256SumForFile(sumsText, updateInfo.SetupAssetName, out expectedSha256))
            {
                throw new SecurityException("SHA256SUMS.txt does not contain a valid SHA-256 entry for " + updateInfo.SetupAssetName + ".");
            }

            if (!string.IsNullOrEmpty(updateInfo.SetupApiSha256Digest) &&
                !ConstantTimeHexEquals(expectedSha256, updateInfo.SetupApiSha256Digest))
            {
                throw new SecurityException("SHA256SUMS.txt digest disagrees with GitHub Releases API asset digest.");
            }

            string updatesRoot = string.IsNullOrWhiteSpace(updatesRootOverride) ? GetDefaultUpdatesRoot() : updatesRootOverride;
            SweepStaleStageDirectories(updatesRoot, StaleStageMaxAge);
            string stageDir = CreateSecureStageDirectory(updatesRoot);
            string targetExePath = Path.Combine(stageDir, updateInfo.SetupAssetName);

            bool verified = false;
            try
            {
                string actualSha256;
                long downloadedBytes;
                using (var sha = SHA256.Create())
                using (var fs = new FileStream(targetExePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, false))
                using (var hashingStream = new CryptoStream(fs, sha, CryptoStreamMode.Write))
                {
                    downloadedBytes = await transport.DownloadToStreamAsync(
                        setupUri,
                        hashingStream,
                        MaxInstallerBytes,
                        updateInfo.SetupAssetSize,
                        progress,
                        ct).ConfigureAwait(false);

                    ct.ThrowIfCancellationRequested();
                    hashingStream.FlushFinalBlock();
                    fs.Flush(true);
                    actualSha256 = BytesToLowerHex(sha.Hash);
                }

                if (progress != null)
                {
                    progress.Report(new UpdateDownloadProgress
                    {
                        BytesReceived = downloadedBytes,
                        TotalBytes = updateInfo.SetupAssetSize,
                        VerifyingHash = true
                    });
                }

                if (downloadedBytes < minInstallerBytes)
                {
                    throw new SecurityException("Downloaded installer is unexpectedly small (" + downloadedBytes + " bytes).");
                }
                if (downloadedBytes != updateInfo.SetupAssetSize)
                {
                    throw new SecurityException(
                        "Downloaded byte count (" + downloadedBytes + ") does not match expected asset size (" + updateInfo.SetupAssetSize + ").");
                }
                if (!ConstantTimeHexEquals(actualSha256, expectedSha256))
                {
                    throw new SecurityException(
                        "SHA-256 verification failed for " + updateInfo.SetupAssetName +
                        " (expected " + expectedSha256 + ", got " + actualSha256 + ").");
                }

                verified = true;
                return new VerifiedInstallerResult
                {
                    InstallerPath = targetExePath,
                    StageDirectory = stageDir,
                    VerifiedSha256Hex = actualSha256,
                    FileBytes = downloadedBytes
                };
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested &&
                    (ex is OperationCanceledException || ex is ObjectDisposedException || ex is IOException || ex is WebException))
                {
                    throw new OperationCanceledException("Update download canceled.", ex, ct);
                }
                throw;
            }
            finally
            {
                if (!verified)
                {
                    try { if (File.Exists(targetExePath)) File.Delete(targetExePath); } catch { }
                    try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
                }
            }
        }

        private static string BytesToLowerHex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; ++i)
            {
                sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static string ComputeSha256Hex(byte[] payload)
        {
            using (var sha = SHA256.Create())
            {
                return BytesToLowerHex(sha.ComputeHash(payload ?? new byte[0]));
            }
        }

        internal sealed class DefaultHttpsUpdateTransport : IUpdateHttpTransport
        {
            private static void EnsureModernTls()
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                }
                catch
                {
                }
                try
                {
                    // SecurityProtocolType.Tls13 = 12288 on Windows 11 / .NET 4.8
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288;
                }
                catch
                {
                }
            }

            private static HttpWebRequest CreateRequest(Uri uri, string acceptHeader, bool includeGitHubApiHeaders)
            {
                var req = (HttpWebRequest)WebRequest.Create(uri);
                req.Method = "GET";
                req.AllowAutoRedirect = false;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.UserAgent = "KeyKeyWin-Updater/" + GetCurrentVersion();
                req.Timeout = 20000;
                req.ReadWriteTimeout = 30000;
                if (!string.IsNullOrEmpty(acceptHeader))
                {
                    req.Accept = acceptHeader;
                }
                if (includeGitHubApiHeaders && string.Equals(uri.Host, "api.github.com", StringComparison.OrdinalIgnoreCase))
                {
                    req.Headers["X-GitHub-Api-Version"] = "2022-11-28";
                }
                return req;
            }

            private static bool IsRedirectStatus(HttpStatusCode code)
            {
                int n = (int)code;
                return n == 301 || n == 302 || n == 303 || n == 307 || n == 308;
            }

            private static async Task<HttpWebResponse> SendFollowingTrustedRedirectsAsync(
                Uri initialUri,
                string acceptHeader,
                CancellationToken ct)
            {
                EnsureModernTls();
                Uri current = initialUri;
                for (int hop = 0; hop <= MaxRedirectHops; ++hop)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!IsTrustedGitHubDownloadUri(current))
                    {
                        throw new SecurityException("Blocked untrusted redirect target: " + current.GetLeftPart(UriPartial.Authority));
                    }

                    HttpWebRequest req = CreateRequest(current, acceptHeader, hop == 0);
                    using (var hopTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        hopTimeoutCts.CancelAfter(20000);
                        using (hopTimeoutCts.Token.Register(() => { try { req.Abort(); } catch { } }))
                        {
                            HttpWebResponse resp;
                            try
                            {
                                resp = (HttpWebResponse)await req.GetResponseAsync().ConfigureAwait(false);
                            }
                            catch (WebException wex)
                            {
                                if (ct.IsCancellationRequested)
                                {
                                    throw new OperationCanceledException("Update request canceled.", wex, ct);
                                }
                                if (hopTimeoutCts.IsCancellationRequested)
                                {
                                    throw new TimeoutException("Timed out connecting to " + current.Host + ".", wex);
                                }
                                var errResp = wex.Response as HttpWebResponse;
                                if (errResp != null && IsRedirectStatus(errResp.StatusCode))
                                {
                                    resp = errResp;
                                }
                                else
                                {
                                    if (errResp != null)
                                    {
                                        int code = (int)errResp.StatusCode;
                                        string desc = errResp.StatusDescription ?? "";
                                        errResp.Dispose();
                                        throw new IOException("HTTP " + code + " " + desc);
                                    }
                                    throw;
                                }
                            }
                            catch (ObjectDisposedException odex)
                            {
                                if (ct.IsCancellationRequested)
                                {
                                    throw new OperationCanceledException("Update request canceled.", odex, ct);
                                }
                                if (hopTimeoutCts.IsCancellationRequested)
                                {
                                    throw new TimeoutException("Timed out connecting to " + current.Host + ".", odex);
                                }
                                throw;
                            }

                            if (IsRedirectStatus(resp.StatusCode))
                            {
                                string loc = resp.Headers["Location"];
                                resp.Dispose();
                                if (hop >= MaxRedirectHops)
                                {
                                    throw new SecurityException("Exceeded maximum redirect hops (" + MaxRedirectHops + ").");
                                }
                                Uri nextUri;
                                if (string.IsNullOrWhiteSpace(loc) || !Uri.TryCreate(current, loc.Trim(), out nextUri))
                                {
                                    throw new SecurityException("Invalid redirect Location header.");
                                }
                                if (!IsTrustedGitHubDownloadUri(nextUri))
                                {
                                    throw new SecurityException("Blocked redirect to untrusted host or non-HTTPS URI: " + nextUri.GetLeftPart(UriPartial.Authority));
                                }
                                current = nextUri;
                                continue;
                            }

                            if (resp.StatusCode != HttpStatusCode.OK)
                            {
                                int code = (int)resp.StatusCode;
                                string desc = resp.StatusDescription ?? "";
                                resp.Dispose();
                                throw new IOException("HTTP " + code + " " + desc);
                            }

                            return resp;
                        }
                    }
                }
                throw new SecurityException("Exceeded maximum redirect hops.");
            }

            // .NET Framework 4.8 ConnectStream.ReadAsync ignores CancellationToken and HttpWebRequest.ReadWriteTimeout
            // during in-flight socket reads. Closing the response stream on linked token cancellation/timeout unblocks
            // the read immediately so user Cancel and stall timeouts work deterministically.
            internal static async Task<long> CopyStreamWithTimeoutAndCancelAsync(
                Stream src,
                Stream destination,
                Action abortStream,
                int bufferSize,
                long maxBytes,
                long expectedTotalBytes,
                int readTimeoutMs,
                string sizeExceededLabel,
                string hostLabel,
                IProgress<UpdateDownloadProgress> progress,
                CancellationToken ct)
            {
                using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                using (readCts.Token.Register(() => { try { if (abortStream != null) abortStream(); } catch { } }))
                {
                    byte[] buffer = new byte[bufferSize];
                    long total = 0;
                    var sw = Stopwatch.StartNew();
                    long lastReportMs = -100;
                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (readTimeoutMs > 0)
                        {
                            readCts.CancelAfter(readTimeoutMs);
                        }
                        int read;
                        try
                        {
                            read = await src.ReadAsync(buffer, 0, buffer.Length, readCts.Token).ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            if (ex is OperationCanceledException || ex is ObjectDisposedException || ex is IOException || ex is WebException)
                            {
                                if (ct.IsCancellationRequested)
                                {
                                    throw new OperationCanceledException("Update download canceled.", ex, ct);
                                }
                                if (readCts.IsCancellationRequested)
                                {
                                    throw new TimeoutException("Timed out reading update stream from " + hostLabel + ".", ex);
                                }
                            }
                            throw;
                        }

                        if (read <= 0)
                        {
                            if (ct.IsCancellationRequested)
                            {
                                throw new OperationCanceledException("Update download canceled.", ct);
                            }
                            if (readCts.IsCancellationRequested)
                            {
                                throw new TimeoutException("Timed out reading update stream from " + hostLabel + ".");
                            }
                            break;
                        }

                        ct.ThrowIfCancellationRequested();
                        total += read;
                        if (total > maxBytes)
                        {
                            throw new SecurityException(sizeExceededLabel + " (" + maxBytes + " bytes).");
                        }
                        destination.Write(buffer, 0, read);
                        if (progress != null)
                        {
                            long elapsedMs = sw.ElapsedMilliseconds;
                            if (elapsedMs - lastReportMs >= 100 || (expectedTotalBytes > 0 && total == expectedTotalBytes))
                            {
                                lastReportMs = elapsedMs;
                                progress.Report(new UpdateDownloadProgress
                                {
                                    BytesReceived = total,
                                    TotalBytes = expectedTotalBytes,
                                    VerifyingHash = false
                                });
                            }
                        }
                    }
                    return total;
                }
            }

            public async Task<byte[]> GetBytesAsync(Uri uri, string acceptHeader, long maxBytes, CancellationToken ct)
            {
                using (HttpWebResponse resp = await SendFollowingTrustedRedirectsAsync(uri, acceptHeader, ct).ConfigureAwait(false))
                using (Stream src = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    if (src == null)
                    {
                        throw new IOException("Empty response stream from " + uri.Host);
                    }
                    await CopyStreamWithTimeoutAndCancelAsync(
                        src,
                        ms,
                        () => resp.Close(),
                        16384,
                        maxBytes,
                        0,
                        30000,
                        "Metadata response exceeded maximum allowed size",
                        uri.Host,
                        null,
                        ct).ConfigureAwait(false);
                    return ms.ToArray();
                }
            }

            public async Task<long> DownloadToStreamAsync(
                Uri uri,
                Stream destination,
                long maxBytes,
                long expectedTotalBytes,
                IProgress<UpdateDownloadProgress> progress,
                CancellationToken ct)
            {
                using (HttpWebResponse resp = await SendFollowingTrustedRedirectsAsync(uri, "application/octet-stream", ct).ConfigureAwait(false))
                using (Stream src = resp.GetResponseStream())
                {
                    if (src == null)
                    {
                        throw new IOException("Empty download stream from " + uri.Host);
                    }
                    long reportedTotal = expectedTotalBytes > 0 ? expectedTotalBytes : Math.Max(0, resp.ContentLength);
                    return await CopyStreamWithTimeoutAndCancelAsync(
                        src,
                        destination,
                        () => resp.Close(),
                        65536,
                        maxBytes,
                        reportedTotal,
                        30000,
                        "Installer download exceeded maximum allowed size",
                        uri.Host,
                        progress,
                        ct).ConfigureAwait(false);
                }
            }
        }

        // Hermetic self-test transport validating redirect-hop checks, JSON parsing, SHA-256 verification,
        // tamper cleanup, and protected staging directory ACLs without external network calls.
        private sealed class MockUpdateHttpTransport : IUpdateHttpTransport
        {
            private readonly Dictionary<string, byte[]> _payloads = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, string> _redirects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public void Map(string url, byte[] bytes)
            {
                _payloads[url] = bytes;
            }

            public void MapRedirect(string fromUrl, string toUrl)
            {
                _redirects[fromUrl] = toUrl;
            }

            private Uri ResolveRedirects(Uri initialUri)
            {
                Uri cur = initialUri;
                for (int hop = 0; hop <= MaxRedirectHops; ++hop)
                {
                    if (!IsTrustedGitHubDownloadUri(cur))
                    {
                        throw new SecurityException("Blocked untrusted redirect target: " + cur);
                    }
                    string nextLoc;
                    if (!_redirects.TryGetValue(cur.AbsoluteUri, out nextLoc))
                    {
                        return cur;
                    }
                    if (hop >= MaxRedirectHops)
                    {
                        throw new SecurityException("Exceeded maximum redirect hops.");
                    }
                    Uri nextUri;
                    if (!Uri.TryCreate(cur, nextLoc, out nextUri) || !IsTrustedGitHubDownloadUri(nextUri))
                    {
                        throw new SecurityException("Blocked redirect to untrusted target: " + nextLoc);
                    }
                    cur = nextUri;
                }
                throw new SecurityException("Exceeded maximum redirect hops.");
            }

            public Task<byte[]> GetBytesAsync(Uri uri, string acceptHeader, long maxBytes, CancellationToken ct)
            {
                ct.ThrowIfCancellationRequested();
                Uri resolved = ResolveRedirects(uri);
                byte[] data;
                if (!_payloads.TryGetValue(resolved.AbsoluteUri, out data))
                {
                    throw new IOException("Mock HTTP 404: " + resolved.AbsoluteUri);
                }
                if (data.Length > maxBytes)
                {
                    throw new SecurityException("Payload exceeded maxBytes.");
                }
                return Task.FromResult(data);
            }

            public Task<long> DownloadToStreamAsync(
                Uri uri,
                Stream destination,
                long maxBytes,
                long expectedTotalBytes,
                IProgress<UpdateDownloadProgress> progress,
                CancellationToken ct)
            {
                ct.ThrowIfCancellationRequested();
                Uri resolved = ResolveRedirects(uri);
                byte[] data;
                if (!_payloads.TryGetValue(resolved.AbsoluteUri, out data))
                {
                    throw new IOException("Mock HTTP 404: " + resolved.AbsoluteUri);
                }
                if (data.Length > maxBytes)
                {
                    throw new SecurityException("Payload exceeded maxBytes.");
                }
                destination.Write(data, 0, data.Length);
                if (progress != null)
                {
                    progress.Report(new UpdateDownloadProgress
                    {
                        BytesReceived = data.Length,
                        TotalBytes = expectedTotalBytes > 0 ? expectedTotalBytes : data.Length,
                        VerifyingHash = false
                    });
                }
                return Task.FromResult((long)data.Length);
            }
        }

        // Simulates .NET Framework 4.8 ConnectStream.ReadAsync behavior, which ignores the passed CancellationToken
        // until the underlying response stream is explicitly closed/aborted.
        private sealed class BlockingNonCancelableStream : Stream
        {
            private readonly TaskCompletionSource<int> _pendingRead = new TaskCompletionSource<int>();
            public bool Aborted { get; private set; }

            public void Abort()
            {
                Aborted = true;
                _pendingRead.TrySetException(new ObjectDisposedException("ConnectStream"));
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return _pendingRead.Task;
            }

            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        }

        private sealed class MidDownloadCancelTransport : IUpdateHttpTransport
        {
            private readonly IUpdateHttpTransport _inner;
            private readonly CancellationTokenSource _ctsToCancel;
            private readonly bool _throwIoExceptionAfterCancel;

            public MidDownloadCancelTransport(IUpdateHttpTransport inner, CancellationTokenSource ctsToCancel, bool throwIoExceptionAfterCancel)
            {
                _inner = inner;
                _ctsToCancel = ctsToCancel;
                _throwIoExceptionAfterCancel = throwIoExceptionAfterCancel;
            }

            public Task<byte[]> GetBytesAsync(Uri uri, string acceptHeader, long maxBytes, CancellationToken ct)
            {
                return _inner.GetBytesAsync(uri, acceptHeader, maxBytes, ct);
            }

            public Task<long> DownloadToStreamAsync(
                Uri uri,
                Stream destination,
                long maxBytes,
                long expectedTotalBytes,
                IProgress<UpdateDownloadProgress> progress,
                CancellationToken ct)
            {
                byte[] partial = new byte[1024];
                destination.Write(partial, 0, partial.Length);
                _ctsToCancel.Cancel();
                if (_throwIoExceptionAfterCancel)
                {
                    throw new IOException("Simulated socket close after user cancel.");
                }
                ct.ThrowIfCancellationRequested();
                return Task.FromResult((long)partial.Length);
            }
        }

        public static void RunUnitTests(string isolatedDir)
        {
            // 1. Current version SSOT matches AssemblyVersion
            string curVer = GetCurrentVersion();
            int cMaj, cMin, cPat;
            string cNorm;
            if (!TryParseStableSemVer(curVer, out cMaj, out cMin, out cPat, out cNorm) || cNorm != curVer)
            {
                throw new Exception("UpdateChecker.GetCurrentVersion returned invalid SemVer: " + curVer);
            }

            // 2. Numeric SemVer ordering & prerelease rejection
            if (CompareSemVer("v1.0.10", "1.0.9") <= 0 ||
                CompareSemVer("1.1.0", "1.0.99") <= 0 ||
                CompareSemVer("1.0.3", "v1.0.3") != 0 ||
                CompareSemVer("1.0.2", "1.0.3") >= 0)
            {
                throw new Exception("UpdateChecker.CompareSemVer failed numeric comparison assertions.");
            }
            int tmpA, tmpB, tmpC;
            string tmpNorm;
            if (TryParseStableSemVer("v1.0.4-rc1", out tmpA, out tmpB, out tmpC, out tmpNorm) ||
                TryParseStableSemVer("1.0", out tmpA, out tmpB, out tmpC, out tmpNorm) ||
                TryParseStableSemVer("v1.0.4+meta", out tmpA, out tmpB, out tmpC, out tmpNorm))
            {
                throw new Exception("TryParseStableSemVer accepted non-stable or malformed version.");
            }

            // 3. Strict HTTPS + GitHub host allowlist
            string[] allowedUrls = new[]
            {
                "https://api.github.com/repos/keithligh/KeyKeyWin/releases/latest",
                "https://github.com/keithligh/KeyKeyWin/releases/download/v1.0.4/KeyKeyWin-Setup-1.0.4.exe",
                "https://objects.githubusercontent.com/github-production-release-asset-2e65be/abc",
                "https://release-assets.githubusercontent.com/github-production-release-asset/def"
            };
            foreach (string u in allowedUrls)
            {
                if (!IsTrustedGitHubDownloadUri(new Uri(u)))
                {
                    throw new Exception("IsTrustedGitHubDownloadUri rejected valid GitHub HTTPS URL: " + u);
                }
            }
            string[] blockedUrls = new[]
            {
                "http://github.com/keithligh/KeyKeyWin/releases/download/v1.0.4/KeyKeyWin-Setup-1.0.4.exe",
                "https://evil-github.com/keithligh/KeyKeyWin/releases/latest",
                "https://evilgithubusercontent.com/payload.exe",
                "https://github.com.evil.org/payload.exe",
                "https://github.com@evil.org/payload.exe",
                "file:///C:/Windows/System32/calc.exe"
            };
            foreach (string u in blockedUrls)
            {
                if (IsTrustedGitHubDownloadUri(new Uri(u)))
                {
                    throw new Exception("IsTrustedGitHubDownloadUri accepted untrusted URL: " + u);
                }
            }
            if (!IsTrustedGitHubHtmlReleaseUri(new Uri("https://github.com/keithligh/KeyKeyWin/releases")) ||
                !IsTrustedGitHubHtmlReleaseUri(new Uri("https://github.com/keithligh/KeyKeyWin/releases/tag/v1.0.4")) ||
                IsTrustedGitHubHtmlReleaseUri(new Uri("https://github.com/keithligh/KeyKeyWin/releases-other")) ||
                IsTrustedGitHubHtmlReleaseUri(new Uri("https://github.com/keithligh/KeyKeyWin/releases2/tag/v1.0.4")) ||
                IsTrustedGitHubHtmlReleaseUri(new Uri("https://github.com/other/repo/releases/tag/v1.0.4")))
            {
                throw new Exception("IsTrustedGitHubHtmlReleaseUri failed repository path boundary check.");
            }

            // 4. End-to-end release check, trusted redirect, SHA256SUMS + API digest verification, and ACL check
            byte[] fakeSetupBytes = new byte[4096];
            for (int i = 0; i < fakeSetupBytes.Length; ++i)
            {
                fakeSetupBytes[i] = (byte)((i * 31 + 7) & 0xFF);
            }
            string validHash = ComputeSha256Hex(fakeSetupBytes);
            string bomParsedHash;
            if (!TryParseSha256SumForFile("\uFEFF" + validHash + "  KeyKeyWin-Setup-9.9.9.exe\r\n", "KeyKeyWin-Setup-9.9.9.exe", out bomParsedHash) ||
                !ConstantTimeHexEquals(bomParsedHash, validHash))
            {
                throw new Exception("TryParseSha256SumForFile failed to parse UTF-8 BOM-prefixed SHA256SUMS.txt line.");
            }
            string setupDownloadUrl = "https://github.com/keithligh/KeyKeyWin/releases/download/v9.9.9/KeyKeyWin-Setup-9.9.9.exe";
            string setupRedirectTarget = "https://objects.githubusercontent.com/keykeywin/KeyKeyWin-Setup-9.9.9.exe";
            string sumsDownloadUrl = "https://github.com/keithligh/KeyKeyWin/releases/download/v9.9.9/SHA256SUMS.txt";
            string sumsBody = validHash + "  KeyKeyWin-Setup-9.9.9.exe\n" +
                              "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef  KeyKeyWin-Portable-9.9.9-win11.zip\n";

            string releaseJson =
                "{" +
                "\"tag_name\":\"v9.9.9\"," +
                "\"html_url\":\"https://github.com/keithligh/KeyKeyWin/releases/tag/v9.9.9\"," +
                "\"draft\":false,\"prerelease\":false," +
                "\"assets\":[" +
                "{\"name\":\"KeyKeyWin-Setup-9.9.9.exe\",\"browser_download_url\":\"" + setupDownloadUrl + "\",\"size\":" + fakeSetupBytes.Length + ",\"digest\":\"sha256:" + validHash + "\"}," +
                "{\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"" + sumsDownloadUrl + "\",\"size\":" + Encoding.UTF8.GetByteCount(sumsBody) + "}" +
                "]}";

            var mock = new MockUpdateHttpTransport();
            mock.Map(LatestReleaseApiUrl, Encoding.UTF8.GetBytes(releaseJson));
            mock.Map(sumsDownloadUrl, Encoding.UTF8.GetBytes(sumsBody));
            mock.MapRedirect(setupDownloadUrl, setupRedirectTarget);
            mock.Map(setupRedirectTarget, fakeSetupBytes);

            UpdateCheckResult checkRes = CheckLatestReleaseAsync("1.0.3", mock, CancellationToken.None).GetAwaiter().GetResult();
            if (checkRes.Status != UpdateCheckStatus.UpdateAvailable ||
                checkRes.LatestVersion != "9.9.9" ||
                checkRes.SetupAssetName != "KeyKeyWin-Setup-9.9.9.exe")
            {
                throw new Exception("UpdateChecker failed to detect newer v9.9.9 release: status=" + checkRes.Status + ", err=" + checkRes.ErrorMessage);
            }

            // Up-to-date check when installed >= remote
            UpdateCheckResult upToDate = CheckLatestReleaseAsync("9.9.9", mock, CancellationToken.None).GetAwaiter().GetResult();
            if (upToDate.Status != UpdateCheckStatus.UpToDate)
            {
                throw new Exception("UpdateChecker did not report UpToDate when installed == remote.");
            }

            // Seed a stale stage-* dir (>24h) to verify SweepStaleStageDirectories removes it cleanly
            string updatesRoot = Path.Combine(isolatedDir, "updates_stage_test");
            Directory.CreateDirectory(updatesRoot);
            string staleDir = Path.Combine(updatesRoot, "stage-00000000000000000000000000000001");
            Directory.CreateDirectory(staleDir);
            DateTime oldTime = DateTime.UtcNow.AddHours(-48);
            Directory.SetCreationTimeUtc(staleDir, oldTime);
            Directory.SetLastWriteTimeUtc(staleDir, oldTime);

            VerifiedInstallerResult verifiedRes = DownloadAndVerifyInstallerAsync(
                checkRes, mock, updatesRoot, 1024, null, CancellationToken.None).GetAwaiter().GetResult();
            if (Directory.Exists(staleDir))
            {
                throw new Exception("SweepStaleStageDirectories did not remove stale 48h stage directory.");
            }
            if (!File.Exists(verifiedRes.InstallerPath) ||
                !ConstantTimeHexEquals(verifiedRes.VerifiedSha256Hex, validHash) ||
                verifiedRes.FileBytes != fakeSetupBytes.Length)
            {
                throw new Exception("VerifiedInstallerResult mismatch after valid download.");
            }

            // Verify staging directory ACL is protected and grants zero Everyone / Users / AppContainer access
            DirectorySecurity stageAcl = Directory.GetAccessControl(verifiedRes.StageDirectory, AccessControlSections.Access);
            if (!stageAcl.AreAccessRulesProtected)
            {
                throw new Exception("Update staging directory ACL must protect against inheritance.");
            }
            var everyoneSid = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
            var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            var appPkgSid = new SecurityIdentifier("S-1-15-2-1");
            foreach (FileSystemAccessRule rule in stageAcl.GetAccessRules(true, false, typeof(SecurityIdentifier)))
            {
                if (rule.IdentityReference.Equals(everyoneSid) ||
                    rule.IdentityReference.Equals(usersSid) ||
                    rule.IdentityReference.Equals(appPkgSid))
                {
                    throw new Exception("Update staging directory ACL leaked broad SID: " + rule.IdentityReference);
                }
            }

            // 5. Tampered payload (1 flipped byte) MUST throw SecurityException and delete stage dir
            byte[] tamperedBytes = (byte[])fakeSetupBytes.Clone();
            tamperedBytes[123] ^= 0xFF;
            mock.Map(setupRedirectTarget, tamperedBytes);
            int stageCountBefore = Directory.GetDirectories(updatesRoot, "stage-*").Length;
            bool tamperBlocked = false;
            try
            {
                DownloadAndVerifyInstallerAsync(checkRes, mock, updatesRoot, 1024, null, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (SecurityException)
            {
                tamperBlocked = true;
            }
            if (!tamperBlocked)
            {
                throw new Exception("UpdateChecker failed to reject tampered installer bytes.");
            }
            if (Directory.GetDirectories(updatesRoot, "stage-*").Length != stageCountBefore)
            {
                throw new Exception("UpdateChecker left tampered stage directory behind on SHA-256 mismatch.");
            }

            // 6. Untrusted redirect hop MUST throw SecurityException
            mock.MapRedirect(setupDownloadUrl, "https://untrusted.example.com/KeyKeyWin-Setup-9.9.9.exe");
            bool redirectBlocked = false;
            try
            {
                DownloadAndVerifyInstallerAsync(checkRes, mock, updatesRoot, 1024, null, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (SecurityException)
            {
                redirectBlocked = true;
            }
            if (!redirectBlocked)
            {
                throw new Exception("UpdateChecker failed to block redirect to untrusted host.");
            }

            // 7. Missing SHA256SUMS.txt asset MUST fail closed
            string missingSumsJson =
                "{\"tag_name\":\"v9.9.9\",\"draft\":false,\"prerelease\":false,\"assets\":[" +
                "{\"name\":\"KeyKeyWin-Setup-9.9.9.exe\",\"browser_download_url\":\"" + setupDownloadUrl + "\",\"size\":" + fakeSetupBytes.Length + "}" +
                "]}";
            var missingSumsMock = new MockUpdateHttpTransport();
            missingSumsMock.Map(LatestReleaseApiUrl, Encoding.UTF8.GetBytes(missingSumsJson));
            UpdateCheckResult missingSumsRes = CheckLatestReleaseAsync("1.0.3", missingSumsMock, CancellationToken.None).GetAwaiter().GetResult();
            if (missingSumsRes.Status != UpdateCheckStatus.Error)
            {
                throw new Exception("UpdateChecker did not fail closed when SHA256SUMS.txt asset was missing.");
            }

            // 8. Mismatched GitHub API asset.digest vs SHA256SUMS.txt MUST throw SecurityException
            var mismatchInfo = new UpdateCheckResult
            {
                Status = UpdateCheckStatus.UpdateAvailable,
                CurrentVersion = "1.0.3",
                LatestVersion = "9.9.9",
                ReleasePageUrl = checkRes.ReleasePageUrl,
                SetupAssetName = checkRes.SetupAssetName,
                SetupDownloadUrl = setupDownloadUrl,
                SetupAssetSize = fakeSetupBytes.Length,
                SetupApiSha256Digest = "ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff",
                Sha256SumsDownloadUrl = sumsDownloadUrl
            };
            mock.MapRedirect(setupDownloadUrl, setupRedirectTarget);
            mock.Map(setupRedirectTarget, fakeSetupBytes);
            bool digestConflictBlocked = false;
            try
            {
                DownloadAndVerifyInstallerAsync(mismatchInfo, mock, updatesRoot, 1024, null, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (SecurityException)
            {
                digestConflictBlocked = true;
            }
            if (!digestConflictBlocked)
            {
                throw new Exception("UpdateChecker did not reject conflicting SHA256SUMS.txt vs GitHub API asset digest.");
            }

            // 9. Mid-download cancellation MUST throw OperationCanceledException and leave zero partial stage dirs
            int stageBeforeCancel = Directory.GetDirectories(updatesRoot, "stage-*").Length;
            foreach (bool useIoEx in new[] { false, true })
            {
                using (var cancelCts = new CancellationTokenSource())
                {
                    var cancelTransport = new MidDownloadCancelTransport(mock, cancelCts, useIoEx);
                    bool canceledCleanly = false;
                    try
                    {
                        DownloadAndVerifyInstallerAsync(checkRes, cancelTransport, updatesRoot, 1024, null, cancelCts.Token).GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException)
                    {
                        canceledCleanly = true;
                    }
                    if (!canceledCleanly)
                    {
                        throw new Exception("Mid-download cancel did not throw OperationCanceledException (useIoEx=" + useIoEx + ").");
                    }
                }
                if (Directory.GetDirectories(updatesRoot, "stage-*").Length != stageBeforeCancel)
                {
                    throw new Exception("Mid-download cancel leaked partial staging directory (useIoEx=" + useIoEx + ").");
                }
            }

            // 10. CopyStreamWithTimeoutAndCancelAsync unblocks non-cancelable .NET 4.8 ConnectStream reads on cancel and timeout
            using (var blockingSrc = new BlockingNonCancelableStream())
            using (var dst = new MemoryStream())
            using (var userCts = new CancellationTokenSource())
            {
                Task<long> readTask = DefaultHttpsUpdateTransport.CopyStreamWithTimeoutAndCancelAsync(
                    blockingSrc, dst, () => blockingSrc.Abort(), 4096, 1024 * 1024, 0, 10000, "Overflow", "github.com", null, userCts.Token);
                userCts.Cancel();
                bool sawCancel = false;
                try
                {
                    readTask.GetAwaiter().GetResult();
                }
                catch (OperationCanceledException)
                {
                    sawCancel = true;
                }
                if (!sawCancel || !blockingSrc.Aborted)
                {
                    throw new Exception("CopyStreamWithTimeoutAndCancelAsync failed to abort non-cancelable stream on user cancellation.");
                }
            }
            using (var stalledSrc = new BlockingNonCancelableStream())
            using (var dst = new MemoryStream())
            {
                bool sawTimeout = false;
                try
                {
                    DefaultHttpsUpdateTransport.CopyStreamWithTimeoutAndCancelAsync(
                        stalledSrc, dst, () => stalledSrc.Abort(), 4096, 1024 * 1024, 0, 80, "Overflow", "github.com", null, CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (TimeoutException)
                {
                    sawTimeout = true;
                }
                if (!sawTimeout || !stalledSrc.Aborted)
                {
                    throw new Exception("CopyStreamWithTimeoutAndCancelAsync failed to abort stalled stream on read timeout.");
                }
            }

            // 11. ResolveCanonicalLocalAppData remains immune to transient USERPROFILE overrides
            string prevProf = Environment.GetEnvironmentVariable("USERPROFILE");
            try
            {
                Environment.SetEnvironmentVariable("USERPROFILE", isolatedDir);
                string canonicalLocal = WinFormsDpiHelper.ResolveCanonicalLocalAppData();
                if (string.IsNullOrWhiteSpace(canonicalLocal) ||
                    !Directory.Exists(canonicalLocal) ||
                    canonicalLocal.StartsWith(isolatedDir, StringComparison.OrdinalIgnoreCase))
                {
                    throw new Exception("ResolveCanonicalLocalAppData did not resolve canonical ProfileList Local directory: " + canonicalLocal);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("USERPROFILE", prevProf);
            }
        }
    }
}
