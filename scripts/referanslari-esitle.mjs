// Paket README'lerini skill'in referans klasörüne kurulum bölümüyle birlikte kopyalar.
// Skill eklenti olarak kurulduğunda kitin geri kalanını göremez; bu yüzden kılavuzlar skill'in içinde de bulunur.
// Kullanım: node scripts/referanslari-esitle.mjs   (paket README'si değiştiğinde ve her sürümde çalıştırılır)
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const version = JSON.parse(readFileSync(join(root, 'paketler/node/teksifre-client/package.json'), 'utf8')).version;
const dotnetVersion = /<Version>([^<]+)<\/Version>/.exec(
  readFileSync(join(root, 'paketler/dotnet/TekSifre.Client.AspNetCore/TekSifre.Client.AspNetCore.csproj'), 'utf8'))[1];
const release = 'https://github.com/SSO-Projects/teksifre-kit/releases/download';
const target = join(root, 'plugins/teksifre/skills/teksifre-entegrasyon/referans');

const dotnetInstall = `> Bu dosya \`paketler/dotnet/TekSifre.Client.AspNetCore/README.md\` kopyasıdır (scripts/referanslari-esitle.mjs). Elle düzenlemeyin.

## Kurulum (kit Release'inden)

\`\`\`bash
mkdir teksifre-paketler
curl -L -o teksifre-paketler/TekSifre.Client.AspNetCore.${dotnetVersion}.nupkg ${release}/v${dotnetVersion}/TekSifre.Client.AspNetCore.${dotnetVersion}.nupkg
dotnet new nugetconfig   # yoksa
dotnet nuget add source ./teksifre-paketler --name teksifre --configfile nuget.config
dotnet add <Proje>.csproj package TekSifre.Client.AspNetCore --version ${dotnetVersion}
\`\`\`

\`teksifre-paketler/\` ve \`nuget.config\` depoya eklenir (ekibin geri kalanı da derleyebilsin).

`;

const nodeInstall = `> Bu dosya \`paketler/node/teksifre-client/README.md\` kopyasıdır (scripts/referanslari-esitle.mjs). Elle düzenlemeyin.

## Kurulum (kit Release'inden)

\`\`\`bash
npm install ${release}/v${version}/teksifre-client-${version}.tgz
\`\`\`

`;

function copy(source, header, file) {
  const text = readFileSync(join(root, source), 'utf8');
  const [title, ...rest] = text.split('\n');
  writeFileSync(join(target, file), `${title}\n\n${header}${rest.join('\n').replace(/^\n+/, '')}`);
}

copy('paketler/dotnet/TekSifre.Client.AspNetCore/README.md', dotnetInstall, 'dotnet.md');
copy('paketler/node/teksifre-client/README.md', nodeInstall, 'node.md');
console.log(`referans/dotnet.md (v${dotnetVersion}) ve referans/node.md (v${version}) güncellendi.`);
