using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

// Normally emitted by the SDK from the net10.0-windows target, as "Windows7.0" - which is why
// Directory.Build.props switches that emission off (GenerateSupportedOSPlatformAttribute) while
// generating the version attributes: beside this one, CA1416 went by the SDK's 7.0 and the
// Windows 11 floor stopped counting. PlatformAttributeTests pins that there is exactly one.
// Without any, every call into WinForms or the registry raises CA1416 ("this call site is
// reachable on all platforms"), because nothing tells the analyzer the assembly is Windows-only.
//
// The version is the Windows 11 baseline, and it is declared here rather than by moving the
// target framework to net10.0-windows10.0.22000.0. That TFM would set TargetPlatformVersion
// to 10.0, which makes the SDK add a FrameworkReference on the Windows SDK projections
// (CsWinRT) - a dependency this project does not want. Setting the SupportedOSPlatformVersion
// property instead is a hard build error while TargetPlatformVersion is 7.0. This attribute is
// exactly what the SDK would have emitted from that property, and is subject to neither.
[assembly: SupportedOSPlatform("windows10.0.22000.0")]

// General Information about an assembly is controlled through the following 
// set of attributes. Change these attribute values to modify the information
// associated with an assembly.
[assembly: AssemblyTitle("mRemoteUG.Tests")]
[assembly: AssemblyDescription("")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyProduct("mRemoteUG.Tests")]
[assembly: AssemblyCopyright("Copyright ©  2016")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

// Setting ComVisible to false makes the types in this assembly not visible 
// to COM components.  If you need to access a type in this assembly from 
// COM, set the ComVisible attribute to true on that type.
[assembly: ComVisible(false)]

// The following GUID is for the ID of the typelib if this project is exposed to COM
[assembly: Guid("4e9583d3-2b1b-419d-bda5-f06e70e03b50")]

// The whole run on one STA thread, as the real application's UI is. FrmMain.Default is a
// process-wide singleton whose window belongs to the thread that created it, and Windows destroys
// that window when the thread ends. Under VSTest (Stryker's runner) the test host's thread is MTA,
// so NUnit gave each [Apartment(STA)] fixture a thread of its own that ended with the fixture:
// the main window died with the first fixture that touched it, and later fixtures sent their
// messages to a dead handle (#436). Microsoft Testing Platform already ran every fixture on one
// thread. Fixtures keep their own [Apartment(STA)] so that each states what it needs.
[assembly: NUnit.Framework.Apartment(System.Threading.ApartmentState.STA)]

// Properties\Resources.resx is the neutral resources, in English, as the application's are (CA1824).
[assembly: NeutralResourcesLanguage("en")]

// No version attributes here: they are computed from the git tags in Directory.Build.props
// and emitted by the SDK. See ADR-0030.

