using System.Reflection;
using System.Runtime.CompilerServices;

// Information about this assembly is defined by the following attributes. 
// Change them to the values specific to your project.

[assembly: AssemblyTitle("HSB")]
[assembly: AssemblyDescription("Http Server Boxed")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("Lorenzo L. Concas")]
[assembly: AssemblyProduct("HSB-#")]
[assembly: AssemblyCopyright("Copyright © 2021-2026 Lorenzo L. Concas")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

// The assembly version has the format "{Major}.{Minor}.{Build}.{Revision}".
// The form "{Major}.{Minor}.*" will automatically update the build and revision,
// and "{Major}.{Minor}.{Build}.*" will update just the revision.

[assembly: AssemblyVersion("0.4.1.*")]
[assembly: AssemblyInformationalVersion("0.4.1")]
[assembly: InternalsVisibleTo("HSB.Tests")]
// first-party applications of this repository that use library internals (not part of the public API)
[assembly: InternalsVisibleTo("Bootstrapper")]
[assembly: InternalsVisibleTo("Runner")]
[assembly: InternalsVisibleTo("WebSockets")]

// The following attributes are used to specify the signing key for the assembly, 
// if desired. See the Mono documentation for more information about signing.

//[assembly: AssemblyDelaySign(false)]
//[assembly: AssemblyKeyFile("")]
