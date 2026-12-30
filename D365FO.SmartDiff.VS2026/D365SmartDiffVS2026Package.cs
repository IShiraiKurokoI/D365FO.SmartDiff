using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using D365FO.SmartDiff;

namespace D365FO.SmartDiff.VS2026
{
	// Assign the VS Guid that matches the VSIX manifest to this package.
	[Guid(Guids.VS2026PackageGuidString)]
	public sealed class D365SmartDiffVS2026Package : D365SmartDiffPackage
	{ }
}
