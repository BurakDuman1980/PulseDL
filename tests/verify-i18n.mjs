import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import assert from "node:assert/strict";

const root = path.resolve(import.meta.dirname, "..");
const i18nCode = fs.readFileSync(path.join(root, "src/PulseDL.App/wwwroot/i18n.js"), "utf8");
const htmlCode = fs.readFileSync(path.join(root, "src/PulseDL.App/wwwroot/index.html"), "utf8");

const sandbox = { window: {} };
vm.runInNewContext(i18nCode, sandbox);

const { PULSE_LANGUAGES, PULSE_TRANSLATIONS } = sandbox.window;
const expectedLangs = ["en", "tr", "es", "pt", "it", "de", "fr", "zh", "ja", "ko"];

assert.equal(PULSE_LANGUAGES[0].code, "en", "Default language first in list must be English");
assert.deepEqual(
  Array.from(PULSE_LANGUAGES, (l) => l.code),
  expectedLangs,
  "Supported languages list must match all 10 required languages"
);

const enKeys = Object.keys(PULSE_TRANSLATIONS.en);
assert.ok(enKeys.length > 50, "Expected rich English translation dictionary");

for (const lang of expectedLangs) {
  const dict = PULSE_TRANSLATIONS[lang];
  assert.ok(dict, `Missing translation dictionary for ${lang}`);
  for (const key of enKeys) {
    assert.equal(typeof dict[key], "string", `Missing key '${key}' in '${lang}'`);
    assert.ok(dict[key].trim().length > 0, `Empty key '${key}' in '${lang}'`);
  }
}

const attrMatches = [...htmlCode.matchAll(/data-i18n(?:-(?:placeholder|title))?="([^"]+)"/g)].map((m) => m[1]);
assert.ok(attrMatches.length > 20);
for (const key of attrMatches) {
  assert.ok(Object.hasOwn(PULSE_TRANSLATIONS.en, key), `HTML references unknown i18n key '${key}'`);
}

console.log(`i18n verification passed: ${expectedLangs.length} languages, ${enKeys.length} keys each, ${attrMatches.length} HTML bindings.`);
