namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>The tools that tests check the output against.</summary>
internal enum Oracle
{
    /// <summary>isxps.exe of the Windows SDK, the validator of the XPS standard.</summary>
    Isxps,

    /// <summary>The metafile player of GDI+, through tools/rendering/ProbeGdi.</summary>
    GdiPlus,

    /// <summary>A headless Edge or Chrome that draws SVG.</summary>
    SvgBrowser,

    /// <summary>The JPEG XR files that the Windows imaging encoder writes for DRIT.Drawing (internal/Tools/JxrFixtures there), with the pixels the Windows decoder returns for them.</summary>
    JpegXrFixtures,
}

/// <summary>
/// What a test does when the tool it checks against is not there: it is inconclusive, or a failure when the environment variable of the tool (DRIT_ISXPS_REQUIRED,
/// DRIT_GDIPLUS_REQUIRED, DRIT_SVG_BROWSER_REQUIRED, DRIT_JXR_FIXTURES_REQUIRED) is "true" (the pipelines set the ones their machines can meet), so that a machine without a tool cannot report as passed
/// a check that did not run.
/// </summary>
internal static class OracleGate
{
    internal static string RequiredVariable(Oracle oracle) => oracle switch
    {
        Oracle.Isxps => "DRIT_ISXPS_REQUIRED",
        Oracle.GdiPlus => "DRIT_GDIPLUS_REQUIRED",
        Oracle.JpegXrFixtures => "DRIT_JXR_FIXTURES_REQUIRED",
        _ => "DRIT_SVG_BROWSER_REQUIRED",
    };

    internal static void Unavailable(Oracle oracle, string reason)
    {
        var variable = RequiredVariable(oracle);
        if (string.Equals(Environment.GetEnvironmentVariable(variable), "true", StringComparison.OrdinalIgnoreCase))
        {
            Assert.Fail(reason + " (" + variable + " is true, so this is a failure.)");
        }

        Assert.Inconclusive(reason);
    }
}
