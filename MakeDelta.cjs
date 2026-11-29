const fs = require("node:fs");
const zlib = require("node:zlib");
const { createHash } = require("node:crypto");

const [originalFile, patchedFile, outputFile] = process.argv.slice(2);
const original = zlib.inflateSync(fs.readFileSync(originalFile).subarray(16));
const patched = zlib.inflateSync(fs.readFileSync(patchedFile).subarray(16));
const matchStride = 16;
const anchors = new Map();
for (let i = 0; i + matchStride <= original.length; i += matchStride) {
    const key = original.readBigUInt64LE(i);
    if (!anchors.has(key)) anchors.set(key, []);
    const offsets = anchors.get(key);
    if (offsets.length < 16) offsets.push(i);
}

function record(tag, a, b) {
    const record = Buffer.alloc(tag === 0 ? 9 : 5);
    record[0] = tag;
    record.writeUInt32LE(a, 1);
    if (tag === 0) record.writeUInt32LE(b, 5);
    return record;
}

const records = [];
let position = 0;
let literalStart = 0;
let literalBytes = 0;
function flushLiteral(end) {
    if (end === literalStart) return;
    const bytes = patched.subarray(literalStart, end);
    records.push(record(1, bytes.length), bytes);
    literalBytes += bytes.length;
}

while (position + matchStride <= patched.length) {
    const offsets = anchors.get(patched.readBigUInt64LE(position)) || [];
    let source = -1;
    let length = 0;
    let backwards = 0;
    for (const offset of offsets) {
        let next = 0;
        while (position + next < patched.length && offset + next < original.length &&
            patched[position + next] === original[offset + next]) next++;
        if (next < matchStride || next <= length) continue;
        let previous = 0;
        while (position - previous > literalStart && offset - previous > 0 &&
            patched[position - previous - 1] === original[offset - previous - 1]) previous++;
        source = offset;
        length = next;
        backwards = previous;
    }
    if (source < 0) {
        position++;
        continue;
    }
    flushLiteral(position - backwards);
    records.push(record(0, source - backwards, length + backwards));
    position += length;
    literalStart = position;
}
flushLiteral(patched.length);
if (literalBytes > 128 * 1024) throw new Error("Patch unexpectedly includes too much literal data");

const header = Buffer.alloc(44);
header.write("RQD1");
header.writeUInt32LE(patched.length, 4);
header.writeUInt32LE(original.length, 8);
createHash("sha256").update(patched).digest().copy(header, 12);
fs.writeFileSync(outputFile, Buffer.concat([header, ...records]));
process.stdout.write("Delta: " + literalBytes + " literal bytes; output SHA-256 " +
    createHash("sha256").update(patched).digest("hex") + "\n");
