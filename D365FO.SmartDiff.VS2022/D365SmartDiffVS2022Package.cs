using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using D365FO.SmartDiff;

namespace D365FO.SmartDiff.VS2022
{
	// Assign the VS 2022 Guid that matches the VSIX manifest to this package.
	[Guid(Guids.VS2022PackageGuidString)]
	public sealed class D365SmartDiffVS2022Package : D365SmartDiffPackage
	{ }
}
