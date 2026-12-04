namespace QoreAnalytics.Applications.Configurations
{
    /// <summary>
    /// Configurações de execução do servidor Playwright MCP.
    /// </summary>
    public class PlaywrightMcpSettings
    {
        public string Package { get; set; } = "@playwright/mcp@latest";
        public string? Browser { get; set; }
        public string? ExecutablePath { get; set; }
        public bool Headless { get; set; } = true;
        public string EvidenciasFolder { get; set; } = "wwwroot/evidencias";
        public string ViewportSize { get; set; } = "1280x720";
        public string Capabilities { get; set; } = "devtools";
        public bool Isolated { get; set; } = true;
        public bool AllowUnrestrictedFileAccess { get; set; } = true;
        public bool? NoSandbox { get; set; }
    }
}
