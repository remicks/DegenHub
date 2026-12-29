using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;
using DegenHub.Windows;

namespace DegenHub.Tests;

internal static class PortableRecoveryChecks
{
    private static AppVersion Version(string value) => AppVersion.TryParse(value, out var version) ? version! : throw new Exception("Bad fixture version.");

    public static async Task RunAsync(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-PortableProof-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var signer = RSA.Create(3072);
            var key = new UpdatePublicKey(UpdateManifestVerifier.KeyId(signer), signer.ExportSubjectPublicKeyInfoPem());
            var verifier = new UpdateManifestVerifier([key]);
            var oldZip = Zip(("DegenHub.App.exe", "old exe"), ("DegenHub.Core.dll", "old core"), ("licenses/Font.txt", "license"));
            var newZip = Zip(("DegenHub.App.exe", "new exe"), ("DegenHub.Core.dll", "new core"), ("Added.dll", "brand new"), ("licenses/Font.txt", "license"));
            var now = DateTimeOffset.UtcNow;
            var oldManifest = Manifest("1.0.8", 8, oldZip, now.AddDays(-40), now.AddDays(-20));
            var nextManifest = Manifest("1.0.9", 9, newZip, now.AddMinutes(-1), now.AddDays(5));
            byte[] Raw(UpdateManifest m) => JsonSerializer.SerializeToUtf8Bytes(m);
            byte[] Sign(byte[] b) => JsonSerializer.SerializeToUtf8Bytes(new UpdateSignature(key.Id, "rsa-pss-sha256",
                Convert.ToBase64String(signer.SignData(b, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))));
            var oldRaw = Raw(oldManifest); var oldSig = Sign(oldRaw);
            var nextRaw = Raw(nextManifest); var nextSig = Sign(nextRaw);
            check(verifier.VerifyInstalledInventory(oldRaw, oldSig, Version("1.0.8"), now) == oldManifest,
                "Historical exact signed installed release is eligible for inventory comparison only");
            Reject(() => verifier.Verify(oldRaw, oldSig, "v1.0.8", Version("1.0.7"), ReleaseChannel.Stable, now, null), check, "Expired release remains forbidden as an incoming update");
            Reject(() => verifier.VerifyInstalledInventory(oldRaw, oldSig, Version("1.0.9"), now), check, "Historical ownership proof requires exact installed version");
            Reject(() => verifier.VerifyInstalledInventory(oldRaw, nextSig, Version("1.0.8"), now), check, "Wrong signature cannot authenticate portable inventory");
            Reject(() => verifier.VerifyInstalledInventory(Raw(oldManifest with { Asset = "../unsafe.zip" }), Sign(Raw(oldManifest with { Asset = "../unsafe.zip" })), Version("1.0.8"), now),
                check, "Even signed historical metadata must satisfy path and identity rules");

            var handler = new ReleaseFixture(oldRaw, oldSig, oldZip, nextRaw, nextSig, newZip);
            using var client = new HttpClient(handler);
            var checkpoint = new UpdateCheckpointStore(Path.Combine(root, "state"));
            var service = new SelfUpdateService(new(client), verifier, checkpoint, Version("1.0.8"), Path.Combine(root, "downloads"));
            check((await service.CheckAsync(ReleaseChannel.Stable, default)).DownloadAvailable, "Real self-update service authenticates signed newer release");
            var savedCheckpoint = await checkpoint.LoadAsync(default);
            var proof = await service.DownloadInstalledInventoryAsync(default);
            check(proof.Version == "1.0.8" && proof.Sha256 == oldManifest.Sha256 && savedCheckpoint == await checkpoint.LoadAsync(default),
                "Portable inventory download does not lower or change the high-water checkpoint");
            var update = await service.DownloadAsync(default);
            check(update.Version == "1.0.9" && update.Sha256 == nextManifest.Sha256, "Historical comparison did not overwrite staged newer-release identity");
            var staged = SelfUpdateInstaller.Extract(update, Path.Combine(root, "new"));
            string ExtractOld(string name)
            {
                var app = Path.Combine(root, name);
                ZipFile.ExtractToDirectory(new MemoryStream(oldZip), app);
                return app;
            }
            var app = ExtractOld("portable");
            File.WriteAllText(Path.Combine(app, "notes.txt"), "unrelated");
            check(SelfUpdateInstaller.ReadOwnershipManifest(app) is null, "Raw extracted release has no ownership manifest");
            Reject(() => SelfUpdateInstaller.Apply(staged, app, "1.0.8", "1.0.9"), check, "Raw portable update cannot proceed without first proving ownership");
            using (var transaction = SelfUpdateInstaller.LockInstall(app))
            {
                SelfUpdateInstaller.InitializePortableOwnership(proof, app, "1.0.8", transaction);
                check(SelfUpdateInstaller.ReadOwnershipManifest(app) is { Count: 3 } files && !files.Contains("notes.txt"),
                    "Exact signed comparison adopts only three archive files, not unrelated extras");
                SelfUpdateInstaller.Apply(staged, app, "1.0.8", "1.0.9", transaction);
            }
            check(File.ReadAllText(Path.Combine(app, "DegenHub.App.exe")) == "new exe" && File.ReadAllText(Path.Combine(app, "notes.txt")) == "unrelated" &&
                SelfUpdateInstaller.ReadOwnershipManifest(app)!.Contains("Added.dll"), "Actual signed update preserves unrelated sentinel and records new ownership");
            check(SelfUpdateInstaller.RestorePrevious(app) == "1.0.8" && File.ReadAllText(Path.Combine(app, "DegenHub.App.exe")) == "old exe" &&
                !File.Exists(Path.Combine(app, "Added.dll")) && !SelfUpdateInstaller.ReadOwnershipManifest(app)!.Contains("notes.txt"),
                "Actual rollback restores old bytes and verified portable ownership");
            var changed = ExtractOld("changed");
            File.WriteAllText(Path.Combine(changed, "DegenHub.Core.dll"), "bad core");
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(proof, changed, "1.0.8"), check, "Same-size modified program file cannot be adopted");
            check(SelfUpdateInstaller.ReadOwnershipManifest(changed) is null && File.ReadAllText(Path.Combine(changed, "DegenHub.Core.dll")) == "bad core",
                "Modified file and missing manifest remain as they were");
            var missing = ExtractOld("missing");
            File.Delete(Path.Combine(missing, "licenses", "Font.txt"));
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(proof, missing, "1.0.8"), check, "Missing signed program file prevents adoption");
            check(SelfUpdateInstaller.ReadOwnershipManifest(missing) is null, "No partial record on missing signed file");
            var foreign = ExtractOld("foreign");
            File.WriteAllText(Path.Combine(foreign, "Added.dll"), "unrelated collision");
            SelfUpdateInstaller.InitializePortableOwnership(proof, foreign, "1.0.8");
            Reject(() => SelfUpdateInstaller.Apply(staged, foreign, "1.0.8", "1.0.9"), check, "Unowned target collision still refuses after portable proof");
            check(File.ReadAllText(Path.Combine(foreign, "Added.dll")) == "unrelated collision" && !SelfUpdateInstaller.ReadOwnershipManifest(foreign)!.Contains("Added.dll"),
                "Foreign collision is neither overwritten nor adopted");
            var checkHash = ExtractOld("hash");
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(proof with { Sha256 = new string('0', 64) }, checkHash, "1.0.8"), check, "Proof bytes must still match signed ZIP hash");
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(proof with { Version = "1.0.7" }, checkHash, "1.0.8"), check, "Mismatched proof version rejected at installer boundary");
            File.WriteAllText(Path.Combine(checkHash, SelfUpdateInstaller.OwnershipManifestName), "malformed");
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(proof, checkHash, "1.0.8"), check, "Existing malformed manifest is not reset or replaced");
            check(File.ReadAllText(Path.Combine(checkHash, SelfUpdateInstaller.OwnershipManifestName)) == "malformed", "Corrupt ownership evidence preserved");
            var wrongZip = Path.Combine(root, "invalid.zip");
            var invalidBytes = Zip(("DegenHub.App.exe", "old exe"), ("../outside.txt", "not ours"));
            File.WriteAllBytes(wrongZip, invalidBytes);
            var wrongProof = new VerifiedPortableInventory(wrongZip, "1.0.8", invalidBytes.Length, Hash(invalidBytes));
            var wrongApp = ExtractOld("wrong archive");
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(wrongProof, wrongApp, "1.0.8"), check, "Authenticated-looking ZIP with unsafe path is rejected");
            var linked = ExtractOld("linked");
            var outside = Path.Combine(root, "outside"); Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(outside, "Font.txt"), "license");
            Directory.Delete(Path.Combine(linked, "licenses"), true);
            HubSafetyFileChecks.CreateFixtureLink(Path.Combine(linked, "licenses"), outside);
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(proof, linked, "1.0.8"), check, "Linked existing path refused even when bytes match");
            Directory.Delete(Path.Combine(linked, "licenses"));
            check(File.ReadAllText(Path.Combine(outside, "Font.txt")) == "license", "Outside witness remains unchanged");
            var rolled = ExtractOld("rollback-present");
            Directory.CreateDirectory(Path.Combine(rolled, SelfUpdateInstaller.BackupFolderName));
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(proof, rolled, "1.0.8"), check, "Prior rollback evidence is not adopted or retired");
            handler.TamperInventory = true;
            try { await service.DownloadInstalledInventoryAsync(default); check(false, "Tampered historical package"); }
            catch (InvalidDataException) { check(true, "Same-size tampered historical ZIP refused by actual download service"); }
            handler.TamperInventory = false;

            // Real update command, genuine signed synthetic release staging; restart is only a test callback.
            var uiApp = ExtractOld("portable-command");
            File.WriteAllText(Path.Combine(uiApp, "notes.txt"), "keep");
            var host = new FixtureHost(uiApp);
            var model = new MainViewModel(new Inventory(), new Releases(), new PreferencesStore(Path.Combine(root, "ui-state")), service) { SelfUpdateHost = host };
            await model.InitializeAsync(default);
            await model.SelfUpdateCheckCommand.ExecuteAsync(null);
            var priorHits = handler.ZipCalls;
            await model.SelfUpdateInstallCommand.ExecuteAsync(null);
            check(host.Confirmations == 1 && host.Message.Contains("compare every program file") && handler.ZipCalls == priorHits &&
                  SelfUpdateInstaller.ReadOwnershipManifest(uiApp) is null, "User cancellation leaves portable copy unadopted and downloads no ZIP");
            host.Approve = true;
            await model.SelfUpdateInstallCommand.ExecuteAsync(null);
            check(host.Restarts == 1 && File.ReadAllText(Path.Combine(uiApp, "DegenHub.App.exe")) == "new exe" &&
                File.ReadAllText(Path.Combine(uiApp, "notes.txt")) == "keep", "Actual approved MainViewModel update command adopts only verified files and requests restart");
            var changedIdentityApp = ExtractOld("changed-identity");
            var changedHost = new FixtureHost(changedIdentityApp) { Approve = true };
            var changedModel = new MainViewModel(new Inventory(), new Releases(), new PreferencesStore(Path.Combine(root, "changed-ui-state")),
                new ChangedIdentity(service)) { SelfUpdateHost = changedHost };
            await changedModel.InitializeAsync(default);
            await changedModel.SelfUpdateCheckCommand.ExecuteAsync(null);
            await changedModel.SelfUpdateInstallCommand.ExecuteAsync(null);
            check(changedHost.Restarts == 0 && changedModel.SelfUpdateStatus.Contains("changed after confirmation") &&
                SelfUpdateInstaller.ReadOwnershipManifest(changedIdentityApp) is null && File.ReadAllText(Path.Combine(changedIdentityApp, "DegenHub.App.exe")) == "old exe",
                "Changed confirmed update identity refuses before adopting or replacing portable program files");
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunOfficialPortable(string archive, string manifestFile, string signatureFile, string trustFile, Action<bool, string> check)
    {
        var keys = StrictJson.Read<UpdateKeySet>(File.ReadAllBytes(trustFile), 32768);
        var verifier = new UpdateManifestVerifier(keys.Keys);
        var manifest = verifier.VerifyInstalledInventory(File.ReadAllBytes(manifestFile), File.ReadAllBytes(signatureFile), Version("1.0.8"), DateTimeOffset.UtcNow);
        using (var input = File.OpenRead(archive))
            check(input.Length == manifest.SizeBytes && Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant() == manifest.Sha256,
                "Official v1.0.8 ZIP matches the exact signed publisher size and hash");
        check(manifest.SourceCommit == "3582c290093808c1c1e9d544d453c084fd917ae0", "Official historical manifest identifies pinned source revision");
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-OfficialPortable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var folder = Path.Combine(root, "extracted");
            ZipFile.ExtractToDirectory(archive, folder);
            var count = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count();
            check(SelfUpdateInstaller.ReadOwnershipManifest(folder) is null, "Actual public ZIP has no ownership manifest");
            string witness = Path.Combine(folder, "unowned-qa-sentinel.txt");
            File.WriteAllText(witness, "never adopt");
            var proof = new VerifiedPortableInventory(archive, manifest.Version, manifest.SizeBytes, manifest.Sha256);
            SelfUpdateInstaller.InitializePortableOwnership(proof, folder, manifest.Version);
            var owned = SelfUpdateInstaller.ReadOwnershipManifest(folder)!;
            check(owned.Count == count && !owned.Contains(Path.GetFileName(witness)) && File.ReadAllText(witness) == "never adopt",
                "All actual signed release files are recognized; no unrelated sentinel is adopted");
            File.Delete(Path.Combine(folder, SelfUpdateInstaller.OwnershipManifestName)); // Test fixture only.
            string changed = Path.Combine(folder, "README.md");
            File.AppendAllText(changed, "\nSynthetic QA modification.");
            Reject(() => SelfUpdateInstaller.InitializePortableOwnership(proof, folder, manifest.Version), check, "Modified official release copy fails verification");
            check(SelfUpdateInstaller.ReadOwnershipManifest(folder) is null && File.ReadAllText(witness) == "never adopt",
                "Modified official release remains unadopted; sentinel unchanged");
            Console.WriteLine("Official archive files checked: " + count);
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunRecovery(Action<bool, string> check)
    {
        RunUnresolvedReceiptEvidence(check);
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-RemovalDiscovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var app = Directory.CreateDirectory(Path.Combine(root, "app")).FullName;
            var exe = Path.Combine(app, SelfUpdateInstaller.ExecutableName);
            var dll = Path.Combine(app, "DegenHub.Core.dll");
            var manifest = Path.Combine(app, SelfUpdateInstaller.OwnershipManifestName);
            File.WriteAllText(exe, "exe"); File.WriteAllText(dll, "dll");
            File.WriteAllText(manifest, "[\"DegenHub.App.exe\",\"DegenHub.Core.dll\"]");
            File.WriteAllText(Path.Combine(app, "notes.txt"), "keep");
            var trash = HubInstallation.TrashFolderFor(app); Directory.CreateDirectory(trash);
            var receipt = Path.Combine(trash, HubInstallation.RemovalReceiptName);
            File.WriteAllBytes(receipt, Receipt(app));
            var unrelated = HubInstallation.TrashFolderFor(app); Directory.CreateDirectory(unrelated);
            File.WriteAllBytes(Path.Combine(unrelated, HubInstallation.RemovalReceiptName), Receipt(Path.Combine(root, "elsewhere")));
            File.WriteAllText(Path.Combine(unrelated, "DegenHub.App.exe"), "foreign");
            check(HubInstallation.InspectRemovalRecovery(app) is null, "Empty quarantine and unrelated receipt do not block normal Setup");
            // A clean reinstall after a completed uninstall may use the exact original path.
            // Historical retained quarantine must not prevent an otherwise intact current install.
            File.WriteAllText(Path.Combine(trash, SelfUpdateInstaller.ExecutableName), "previous completed quarantine");
            check(HubInstallation.InspectRemovalRecovery(app) is null && File.ReadAllText(Path.Combine(trash, SelfUpdateInstaller.ExecutableName)) == "previous completed quarantine",
                "An intact registered copy is not blocked by an older retained quarantine, and receipt bytes are preserved");
            File.Delete(Path.Combine(trash, SelfUpdateInstaller.ExecutableName)); // Reset synthetic history to interrupted first move.
            File.Move(dll, Path.Combine(trash, Path.GetFileName(dll)));
            var partial = HubInstallation.InspectRemovalRecovery(app);
            check(partial is { MissingExecutable: false, Candidates.Count: 1 } && partial.Candidates[0].QuarantinedFiles == 1,
                "Stop after first file move is detected even while executable remains");
            var originalManifest = File.ReadAllBytes(manifest);
            File.WriteAllText(manifest, "corrupt");
            check(HubInstallation.InspectRemovalRecovery(app) is { SearchIncomplete: true, Candidates.Count: 1 },
                "Unreadable current manifest does not hide an otherwise associated recovery location");
            File.WriteAllBytes(manifest, originalManifest);
            File.Move(exe, Path.Combine(trash, SelfUpdateInstaller.ExecutableName));
            var afterExe = HubInstallation.InspectRemovalRecovery(app);
            check(afterExe is { MissingExecutable: true, Candidates.Count: 1 } && afterExe.Candidates[0].QuarantinedFiles == 2,
                "Stop after executable quarantine identifies stale registered path and recovery folder");
            File.Move(manifest, Path.Combine(trash, SelfUpdateInstaller.OwnershipManifestName));
            var afterManifest = HubInstallation.InspectRemovalRecovery(app);
            check(afterManifest is { MissingExecutable: true, Candidates.Count: 1 } && afterManifest.Candidates[0].QuarantinedFiles == 3 &&
                afterManifest.Describe().Contains(trash), "Stop after final file move presents exact review candidate");
            File.WriteAllText(dll, "foreign new target");
            var collision = HubInstallation.InspectRemovalRecovery(app);
            check(collision?.Candidates.Single().Conflicts == 1 && File.ReadAllText(dll) == "foreign new target", "Occupied original path is reported without overwriting");
            check(File.ReadAllText(Path.Combine(app, "notes.txt")) == "keep" && File.ReadAllText(Path.Combine(unrelated, "DegenHub.App.exe")) == "foreign" &&
                File.ReadAllBytes(receipt).SequenceEqual(Receipt(app)) && File.ReadAllText(Path.Combine(trash, SelfUpdateInstaller.ExecutableName)) == "exe",
                "Discovery preserves receipt, original unrelated files, quarantine, and foreign sibling byte-for-byte");
            var ambiguous = HubInstallation.TrashFolderFor(app); Directory.CreateDirectory(ambiguous);
            File.WriteAllBytes(Path.Combine(ambiguous, HubInstallation.RemovalReceiptName), Receipt(app, "DegenHub.App.exe", SelfUpdateInstaller.OwnershipManifestName, "../outside.exe"));
            var bad = HubInstallation.InspectRemovalRecovery(app);
            check(bad is { SearchIncomplete: true, Candidates.Count: 1 } && !bad.Describe().Contains(ambiguous),
                "Associated receipt with traversal plan is not offered for recovery, and Setup stops for review");
            Directory.Delete(ambiguous, true);
            var link = HubInstallation.TrashFolderFor(app); HubSafetyFileChecks.CreateFixtureLink(link, unrelated);
            check(HubInstallation.InspectRemovalRecovery(app)?.Candidates.Count == 1, "Linked sibling is never followed");
            Directory.Delete(link);
            Directory.Delete(trash, true);
            check(HubInstallation.InspectRemovalRecovery(app) is { MissingExecutable: true, Candidates.Count: 0 }, "Missing executable with no valid receipt still reports stale registration");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void RunUnresolvedReceiptEvidence(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-UnresolvedReceipt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "app")).FullName;
            var exe = Path.Combine(folder, SelfUpdateInstaller.ExecutableName);
            var dll = Path.Combine(folder, "DegenHub.Core.dll");
            var manifest = Path.Combine(folder, SelfUpdateInstaller.OwnershipManifestName);
            File.WriteAllText(exe, "exe");
            File.WriteAllText(dll, "owned dll");
            File.WriteAllText(manifest, "[\"DegenHub.App.exe\",\"DegenHub.Core.dll\"]");
            File.WriteAllText(Path.Combine(folder, "user-notes.txt"), "keep");
            var trash = HubInstallation.TrashFolderFor(folder); Directory.CreateDirectory(trash);
            var receipt = Path.Combine(trash, HubInstallation.RemovalReceiptName);
            var moved = Path.Combine(trash, Path.GetFileName(dll));
            File.WriteAllText(moved, "old retained dll");
            File.WriteAllBytes(receipt, []);
            check(HubInstallation.InspectRemovalRecovery(folder) is null,
                "Intact current copy is never blocked by an unresolved historical receipt, even with matching DLL");
            File.Delete(moved);
            File.Move(dll, moved);
            var beforeManifest = File.ReadAllBytes(manifest);
            var expectedMoved = File.ReadAllBytes(moved);
            bool HeldForReview()
            {
                var report = HubInstallation.InspectRemovalRecovery(folder);
                return report is { MissingExecutable: false, SearchIncomplete: true, Candidates.Count: 0 } &&
                    !report.Describe().Contains(trash, StringComparison.OrdinalIgnoreCase);
            }
            check(HeldForReview(), "Empty exact-shaped receipt plus matching missing manifest-owned file stops Setup for review, without exposing unassociated candidate");
            var truncated = "{\"Schema\":1,\"OriginalFolder\":"u8.ToArray();
            File.WriteAllBytes(receipt, truncated);
            check(HeldForReview(), "Truncated exact-shaped receipt plus matching missing manifest-owned file stops Setup for review");
            using (new FileStream(receipt, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                check(HeldForReview(), "Locked exact-shaped receipt plus matching missing manifest-owned file stops Setup for review");
            check(File.ReadAllBytes(receipt).SequenceEqual(truncated) && File.ReadAllBytes(moved).SequenceEqual(expectedMoved) &&
                File.ReadAllBytes(manifest).SequenceEqual(beforeManifest) && !File.Exists(dll) &&
                File.ReadAllText(Path.Combine(folder, "user-notes.txt")) == "keep",
                "Unresolved receipt review does not modify original, receipt, quarantine or unrelated bytes");
            File.WriteAllBytes(receipt, Receipt(Path.Combine(root, "another-app")));
            check(HubInstallation.InspectRemovalRecovery(folder) is null,
                "Well-formed receipt explicitly for a different registered location is ignored despite same DLL name");
            File.Delete(receipt);
            check(HubInstallation.InspectRemovalRecovery(folder) is null,
                "Matching file in exact-shaped sibling without a receipt is not recovery association");
            File.WriteAllBytes(receipt, truncated);
            File.Move(moved, Path.Combine(trash, "unassociated.dll"));
            check(HubInstallation.InspectRemovalRecovery(folder) is null,
                "Damaged install plus malformed receipt without exact missing owned relative path does not block normal repair");
            byte[] UnsupportedReceipt(string originalFolder) => JsonSerializer.SerializeToUtf8Bytes(new
            {
                Schema = 2, OriginalFolder = originalFolder,
                Files = new[] { SelfUpdateInstaller.ExecutableName, SelfUpdateInstaller.OwnershipManifestName }
            });
            File.WriteAllBytes(receipt, UnsupportedReceipt(folder + Path.DirectorySeparatorChar));
            check(HeldForReview(), "Exact normalized same-folder receipt with unsupported schema stops for review even without matching missing-file witness");
            File.WriteAllBytes(receipt, UnsupportedReceipt(Path.Combine(root, "another-app")));
            check(HubInstallation.InspectRemovalRecovery(folder) is null,
                "Unsupported-schema receipt explicitly for another folder remains ignored");
            File.WriteAllBytes(receipt, truncated);
            var nonCanonical = Directory.CreateDirectory(Path.Combine(root, ".DegenHub-uninstall-not-a-receipt")).FullName;
            File.WriteAllBytes(Path.Combine(nonCanonical, HubInstallation.RemovalReceiptName), truncated);
            File.WriteAllBytes(Path.Combine(nonCanonical, Path.GetFileName(dll)), expectedMoved);
            check(HubInstallation.InspectRemovalRecovery(folder) is null,
                "Noncanonical sibling name is ignored even with matching file and malformed receipt");
            // An ordinary matching file plus bounded metadata that cannot be read must hold.
            File.Move(Path.Combine(trash, "unassociated.dll"), moved);
            using (var oversized = new FileStream(receipt, FileMode.Create, FileAccess.Write)) oversized.SetLength(1024 * 1024 + 1);
            check(HeldForReview(), "Oversized unresolved receipt is not read and matching missing owned file stops Setup for review");
            File.Delete(moved);
            File.WriteAllText(manifest, "[\"DegenHub.App.exe\",\"DegenHub.Core.dll\",\"nested/owned.dll\"]");
            var witnessRoot = Directory.CreateDirectory(Path.Combine(root, "linked-witness")).FullName;
            var witness = Path.Combine(witnessRoot, "owned.dll"); File.WriteAllText(witness, "outside witness");
            var linked = Path.Combine(trash, "nested"); HubSafetyFileChecks.CreateFixtureLink(linked, witnessRoot);
            try
            {
                check(HubInstallation.InspectRemovalRecovery(folder) is null && File.ReadAllText(witness) == "outside witness",
                    "A matching missing path through a linked ancestor is not corroboration; outside witness is untouched");
            }
            finally { Directory.Delete(linked); }
        }
        finally { Directory.Delete(root, true); }
    }

    internal static byte[] Receipt(string folder, params string[] files) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = 1, OriginalFolder = folder,
        Files = files.Length == 0 ? new[] { "DegenHub.App.exe", "DegenHub.Core.dll", SelfUpdateInstaller.OwnershipManifestName } : files
    });
    private static byte[] Zip(params (string Path, string Text)[] entries)
    {
        using var target = new MemoryStream();
        using (var zip = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (path, text) in entries)
                using (var writer = new StreamWriter(zip.CreateEntry(path).Open())) writer.Write(text);
        return target.ToArray();
    }
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static UpdateManifest Manifest(string version, int sequence, byte[] bytes, DateTimeOffset issued, DateTimeOffset expired) =>
        new(1, "degenhub", UpdateManifestVerifier.Repository, "v" + version, version, sequence, issued, expired, "stable", "win-x64",
            "DegenHub-" + version + "-win-x64.zip", bytes.Length, Hash(bytes), new string('a', 40));
    private static void Reject(Action action, Action<bool, string> check, string message)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException) { check(true, message); return; }
        check(false, message);
    }
    private sealed class ReleaseFixture(byte[] oldManifest, byte[] oldSignature, byte[] oldZip, byte[] nextManifest, byte[] nextSignature, byte[] nextZip) : HttpMessageHandler
    {
        public int ZipCalls;
        public bool TamperInventory;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var url = request.RequestUri!.AbsolutePath;
            bool old = url.Contains("/v1.0.8/", StringComparison.Ordinal);
            byte[] payload;
            if (url.EndsWith("/releases", StringComparison.Ordinal)) payload = """[{"tag_name":"v1.0.9","draft":false,"prerelease":false,"assets":[]}]"""u8.ToArray();
            else if (url.EndsWith("update-manifest.sig.json", StringComparison.Ordinal)) payload = old ? oldSignature : nextSignature;
            else if (url.EndsWith("update-manifest.json", StringComparison.Ordinal)) payload = old ? oldManifest : nextManifest;
            else if (url.EndsWith(".zip", StringComparison.Ordinal)) { ZipCalls++; payload = old ? (TamperInventory ? oldZip.Select(b => (byte)(b ^ 1)).ToArray() : oldZip) : nextZip; }
            else throw new IOException("Unexpected fixture URL " + url);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) });
        }
    }
    private sealed class ChangedIdentity(ISelfUpdateService service) : ISelfUpdateService
    {
        public Task<SelfUpdateResult> CheckAsync(ReleaseChannel channel, CancellationToken token) => service.CheckAsync(channel, token);
        public Task<VerifiedPortableInventory> DownloadInstalledInventoryAsync(CancellationToken token) => service.DownloadInstalledInventoryAsync(token);
        public async Task<VerifiedUpdatePackage> DownloadAsync(CancellationToken token) => (await service.DownloadAsync(token)) with { Version = "1.1.0" };
    }
    private sealed class FixtureHost(string path) : ISelfUpdateHost
    {
        public bool Approve;
        public int Confirmations, Restarts;
        public string Message = "";
        public string AppDirectory => path;
        public string CurrentVersion => "1.0.8";
        public Task<bool> ConfirmSelfUpdateAsync(string title, string message, string action) { Confirmations++; Message = message; return Task.FromResult(Approve); }
        public void RestartIntoInstalled(string previousVersion) => Restarts++;
    }
    private sealed class Inventory : IInstallationInventory
    { public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult([], [])); }
    private sealed class Releases : IReleaseDiscovery
    { public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => Task.FromResult(new ReleaseResult(null, "fixture")); }
}
