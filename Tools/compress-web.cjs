// Copies Builds/WebGL to Builds/WebGL-live with Unity's gzip files recompressed as Brotli: about 25% less to download.
// A step of deploy-web.sh and not of the build, because it takes minutes. Usage: node Tools/compress-web.cjs
const fs = require("fs"), path = require("path"), zlib = require("zlib"), crypto = require("crypto");
const { promisify } = require("util"), brotli = promisify(zlib.brotliCompress), B = zlib.constants;

const from = path.join(__dirname, "../Builds/WebGL"), to = path.join(__dirname, "../Builds/WebGL-live");
const cache = path.join(__dirname, "../Builds/brotli-cache");

async function main() {
  fs.mkdirSync(cache, { recursive: true });
  fs.rmSync(to, { recursive: true, force: true });
  fs.cpSync(from, to, { recursive: true });
  const build = path.join(to, "Build"), page = path.join(to, "index.html");
  let html = fs.readFileSync(page, "utf8");
  await Promise.all(fs.readdirSync(build).filter((name) => name.endsWith(".gz")).map(async (name) => {
    const gz = fs.readFileSync(path.join(build, name));
    const kept = path.join(cache, crypto.createHash("sha256").update(gz).digest("hex") + ".br");
    const raw = zlib.gunzipSync(gz);
    if (!fs.existsSync(kept)) {
      const params = { [B.BROTLI_PARAM_QUALITY]: 11, [B.BROTLI_PARAM_LGWIN]: 24, [B.BROTLI_PARAM_SIZE_HINT]: raw.length };
      fs.writeFileSync(kept + ".part", await brotli(raw, { params }));
      fs.renameSync(kept + ".part", kept);
    }
    const br = fs.readFileSync(kept), brName = name.replace(/\.gz$/, ".br");
    if (!zlib.brotliDecompressSync(br).equals(raw)) throw new Error(`${brName} doesn't match ${name}`);
    if (!html.includes(`Build/${name}`)) throw new Error(`index.html doesn't load ${name}`);
    html = html.replaceAll(`Build/${name}`, `Build/${brName}`);
    fs.writeFileSync(path.join(build, brName), br);
    fs.rmSync(path.join(build, name));
    console.log(`${brName}: ${(gz.length / 1e6).toFixed(1)} -> ${(br.length / 1e6).toFixed(1)} MB`);
  }));
  fs.writeFileSync(page, html);
}

main().catch((error) => { console.error(error); process.exit(1); });
