// Embeds the icon and version info into a Windows .exe (the .NET apphost).
// The .NET SDK only does this when building ON Windows; this lets macOS/Linux builds match.
// Usage: node patch-exe.js <exe> <ico> <version>
import fs from 'node:fs';
import * as ResEdit from 'resedit';
import * as PE from 'pe-library';

const [, , exePath, icoPath, version = '1.0.0'] = process.argv;
const exe = PE.NtExecutable.from(fs.readFileSync(exePath), { ignoreCert: true });
const res = PE.NtExecutableResource.from(exe);

const ico = ResEdit.Data.IconFile.from(fs.readFileSync(icoPath));
ResEdit.Resource.IconGroupEntry.replaceIconsForResource(res.entries, 32512, 1033, ico.icons.map(i => i.data));

const [a, b, c] = version.split('.').map(Number);
const vi = ResEdit.Resource.VersionInfo.fromEntries(res.entries)[0] || ResEdit.Resource.VersionInfo.createEmpty();
vi.setFileVersion(a, b, c, 0, 1033);
vi.setProductVersion(a, b, c, 0, 1033);
vi.setStringValues({ lang: 1033, codepage: 1200 }, {
  FileDescription: 'Ampaian',
  ProductName: 'Ampaian',
  CompanyName: 'Adzim',
  LegalCopyright: '© 2026 Adzim',
  OriginalFilename: 'Ampaian.exe',
  InternalName: 'Ampaian',
  FileVersion: version,
  ProductVersion: version,
});
vi.outputToResourceEntries(res.entries);

res.outputResource(exe);
fs.writeFileSync(exePath, Buffer.from(exe.generate()));
console.log('patched', exePath);
