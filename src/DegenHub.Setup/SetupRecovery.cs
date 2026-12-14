namespace DegenHub.Setup;

public static class SetupRecovery
{
    public static string Describe(bool startedFilePhase, bool filesCommitted, bool registered) =>
        registered
            ? "App files and Windows registration are present. Setup did not finish optional integration. Run Setup again to review the optional steps."
            : filesCommitted
                ? "App files are installed. Windows Installed apps registration was not confirmed. Run Setup again with the same dedicated folder to finish registration."
                : startedFilePhase
                    ? "Setup did not confirm a completed file installation. Retry with the same dedicated folder when no other Setup or DegenHub copy is running. If Setup reports unrelated files, leave them in place and choose another empty folder."
                    : "Setup did not start installing app files. Correct the problem shown above before retrying.";
}
