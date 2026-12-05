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
// Paketler her kit sürümünün dosyaları arasında yayınlanır; indirme adresi o sürümün etiketini kullanır.
const tag = `v${JSON.parse(readFileSync(join(root, 'surum.json'), 'utf8')).skill}`;
const target = join(root, 'plugins/teksifre/skills/teksifre-entegrasyon/referans');

const dotnetInstall = `> Bu dosya \`paketler/dotnet/TekSifre.Client.AspNetCore/README.md\` kopyasıdır (scripts/referanslari-esitle.mjs). Elle düzenlemeyin.

## Kurulum (kit Release'inden)

\`\`\`bash
mkdir teksifre-paketler
curl -L -o teksifre-paketler/TekSifre.Client.AspNetCore.${dotnetVersion}.nupkg ${release}/${tag}/TekSifre.Client.AspNetCore.${dotnetVersion}.nupkg
dotnet new nugetconfig   # yoksa
dotnet nuget add source ./teksifre-paketler --name teksifre --configfile nuget.config
dotnet add <Proje>.csproj package TekSifre.Client.AspNetCore --version ${dotnetVersion}
\`\`\`

\`teksifre-paketler/\` ve \`nuget.config\` depoya eklenir (ekibin geri kalanı da derleyebilsin).

`;

const nodeInstall = `> Bu dosya \`paketler/node/teksifre-client/README.md\` kopyasıdır (scripts/referanslari-esitle.mjs). Elle düzenlemeyin.

## Kurulum (kit Release'inden)

\`\`\`bash
npm install ${release}/${tag}/teksifre-client-${version}.tgz
\`\`\`

`;

function copy(source, header, file) {
  const text = readFileSync(join(root, source), 'utf8');
  const [title, ...rest] = text.split('\n');
  writeFileSync(join(target, file), `${title}\n\n${header}${rest.join('\n').replace(/^\n+/, '')}`);
}

copy('paketler/dotnet/TekSifre.Client.AspNetCore/README.md', dotnetInstall, 'dotnet.md');
copy('paketler/node/teksifre-client/README.md', nodeInstall, 'node.md');
// Skill sürümünün tek kaynağı surum.json'dur: eklenti bildirimi ve SKILL.md ondan damgalanır.
// Sürüm değişmeden gönderilen içerik, eklentiyi kurmuş kişilere ULAŞMAZ (Claude Code sürüm dizgisine bakar).
const surum = JSON.parse(readFileSync(join(root, 'surum.json'), 'utf8'));
if (!/^\d+\.\d+\.\d+$/.test(surum.skill) || surum.degisiklikler?.[0]?.surum !== surum.skill) {
  throw new Error('surum.json: "skill" x.y.z biçiminde olmalı ve degisiklikler listesinin ilk maddesiyle aynı olmalı.');
}
const pluginPath = join(root, 'plugins/teksifre/.claude-plugin/plugin.json');
const plugin = JSON.parse(readFileSync(pluginPath, 'utf8'));
plugin.version = surum.skill;
writeFileSync(pluginPath, JSON.stringify(plugin, null, 2) + '\n');
const skillPath = join(root, 'plugins/teksifre/skills/teksifre-entegrasyon/SKILL.md');
const skill = readFileSync(skillPath, 'utf8');
const damga = /\*\*Skill sürümü: [^*]*\*\*/;
if (!damga.test(skill)) throw new Error('SKILL.md içinde "**Skill sürümü: ...**" satırı bulunamadı.');
writeFileSync(skillPath, skill.replace(damga, `**Skill sürümü: ${surum.skill}**`));
console.log(`Skill sürümü ${surum.skill} (plugin.json ve SKILL.md damgalandı).`);

console.log(`referans/dotnet.md (v${dotnetVersion}) ve referans/node.md (v${version}) güncellendi.`);
