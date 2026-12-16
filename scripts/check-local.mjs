/** Static regression checks for the local fork. Run with node scripts/check-local.mjs. */
import assert from "node:assert/strict";
import { readFileSync, readdirSync, existsSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
const base = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const read = name => readFileSync(join(base, name), "utf8").replaceAll("\r\n", "\n");
function* files(root) {
  for (const item of readdirSync(join(base, root), {withFileTypes:true})) {
    const name = root + "/" + item.name;
    if (item.isDirectory()) yield* files(name);
    else if (/\.(rs|toml|ftl|nsi|nsh)$/.test(item.name)) yield name;
  }
}
const forbidden = [
  /phoecord\.dev|github(?:usercontent)?\.com\/nanda070\/phoecord|api\.github\.com|dV3pVd2aDY/i,
  /LAUNCHCLIENT|LAUNCHPROXY|resume-launch/i,
  /CARGO_PKG_REPOSITORY|PHOECORD_(?:CATALOG|RELEASES?|SITE|UPDATE)[A-Z_]*(?:URL|HOST)/,
  /\b(?:Updater|spawn_launch_check|download_in_background|check_in_background|update_notice|AutoUpdate|ResumeLaunch|UPDATE_KEY|MANIFEST_URL|releases_url)\b/,
];
function check(name, body) {
  for (const pattern of forbidden) assert.doesNotMatch(body, pattern, name + " contains " + pattern);
}
const input = ["Cargo.toml", "TERMS.md", "TERMS.ru.md", ...files("crates")];
for (const file of input) check(file, read(file));
for (const sample of ["https://phoecord.dev/latest", "https://raw.githubusercontent.com/Nanda070/phoecord/main", "PHOECORD_CATALOG_URL", "Updater::check()"]) {
  assert.throws(() => check("negative control", sample));
}
for (const file of ["installer/src/update.rs","installer/src/update_splash.rs","installer-gui/src/update_splash.rs","cli/src/upgrade.rs","installer-gui/src/update.rs","installer-gui/src/tabs/catalog.rs","loader/src/ui/update_notice.rs","installer/update-key.pub","installer/update-key-2.pub"]) {
  assert(!existsSync(join(base,"crates/phoecord-"+file)), "upstream component restored: "+file);
}
const src = name => read("crates/phoecord-" + name + ".rs");
assert.match(src("installer/src/discord_build"), /pub fn manifest\(_http: &dyn Http\)[^{]+\{\s*\(Manifest::builtin\(\), None\)\s*}/);
assert.match(src("catalog/src/lib"), /#\[cfg\(test\)\]\s+mod catalog;/);
assert.match(src("catalog/src/net"), /#\[cfg\(test\)\]\s+pub fn get\(/);
assert.doesNotMatch(read("crates/phoecord-catalog/Cargo.toml").split("[dev-dependencies]")[0], /ureq|reqwest|hyper/);
assert.doesNotMatch(src("cli/src/catalog"), /fetch_index|download\(|stage_entry|stage_zip/);
assert.match(src("installer/src/install"), /if env\.os == Os::Windows \{\s*on\(Phase::Autostart, PhaseState::Skipped\);/);
assert.doesNotMatch(src("installer/src/install"), /discord_autostart::enable/);
assert.doesNotMatch(read("Cargo.lock"), /source = "git\+|minisign-verify/);
// The tray app is a standalone process. Changes to the execution or network surface require review.
for (const file of ["App.cs", "Model.cs", "Tests.cs", "build.ps1", "install.ps1"]) {
  const name = "desktop/" + file;
  check(name, read(name));
  assert.doesNotMatch(read(name), /https?:\/\/|System\.Net|WebClient|HttpClient|DllImport|Process\.Start|\.Run\("|Invoke-(WebRequest|RestMethod)|Download(File|String)/i, name);
}
const table = read("desktop/plugins.tsv").trim().split("\n");
const names = new Set(), ids = new Set();
const settings = src("plugins/src/settings"), builtin = src("plugins/src/lib");
for (const row of table) {
  const [name, id, ...keys] = row.split("\t");
  assert.match(name, /^[A-Za-z0-9_]+$/);
  assert.match(id, /^[a-z0-9_]+$/);
  assert(!names.has(name) && !ids.has(id), "duplicate entry for " + name);
  names.add(name);
  ids.add(id);
  assert(src("plugins/src/" + id).includes('.vencord = Some("' + name + '".into())'), name + " has no mapping");
  assert(builtin.includes(id + "::"), "missing built-in " + id);
  const specs = settings.split('"' + id + '" =>')[1]?.split(/\n        "\w+" =>/)[0];
  for (const key of keys) {
    assert.doesNotMatch(key, /key|secret|token|password|url|cookie|account/i);
    assert(specs?.includes('"' + key + '"'), name + " missing setting " + key);
  }
}
assert.equal(names.size, 35);
assert.match(src("installer/src/vencord"), /include_str!\("[^"]+desktop\/plugins\.tsv"\)/);
assert.match(src("cli/src/main"), /sync_local_profile\(&paths, &mut cfg\)/);
assert.match(src("cli/src/main"), /l\.also_inject\.is_empty\(\) && cfg\.phoenix\.also_inject\.is_empty\(\)/);
assert.doesNotMatch(src("cli/src/main") + src("loader/src/start"), /PackageSet::new|\.watch_packages\(|&(?:cfg\.phoenix|l)\.also_inject/);
assert.match(src("proxy/src/server"), /local\.ip\(\)\.is_loopback\(\)[\s\S]+TcpListener::bind\(local\)/);
console.log("PASS: checked desktop sources and " + names.size + " plugin mappings.");
console.log("PASS: checked "+input.length+" files and 4 negative controls. Static checks only.");
