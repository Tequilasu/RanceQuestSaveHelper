const fs = require("node:fs");
const zlib = require("node:zlib");

const labels = {
    LOAD: "d1a1d4f1b6c1b5b5",
    SAVE: "d1a1d4f1b4e6b5b5",
    QUEST: "c8cecef1",
    SAVED: "d2d1b4e6b5b5",
    EMPTY: "bfd5b2dbcebb",
    AUTO: "d7eebdfcd7d4b6afb4e6b5b5",
    PREV: "c9cfd2bbd2b3",
    NEXT: "cfc2d2bbd2b3",
    BACK: "b7b5bbd8",
    UNSAFE: "d5e2b8f6b3a1beb0cedeb7a8b1a3c1f4b5b1c7b0bdf8b6c8a1a3c7ebbbd8b5bdb3c7d5f2bbf2c8cecef1b5d8cdbcbaf3b4e6b5b5a1a3",
    OK: "c8b7b6a8",
    REPLACE: "b8b2b8c7d5e2b8f6b2dbcebbb5c4bec9b4e6b5b5a3bf",
    DONE: "b4e6b5b5cdeab3c9a1a3",
    ERROR: "d0b4c8ebcaa7b0dca3acc7ebd6d8cad4a1a3",
    SUSPEND: "d6d0b6cfb2a2cdcbb3f6",
};
const sections = [["MSG0", "MAIN"], ["STR0", "FNAM"]];

function unpack(file) {
    const binary = fs.readFileSync(file);
    if (!binary.subarray(0, 4).equals(Buffer.from([65, 73, 50, 0]))) throw new Error("Unexpected AIN container");
    const header = binary.subarray(0, 16);
    const data = zlib.inflateSync(binary.subarray(16));
    if (data.length !== header.readUInt32LE(8)) throw new Error("Unexpected AIN length");
    return { header, data };
}

function locate(data, tag, nextTag) {
    for (let start = data.indexOf(tag); start >= 0; start = data.indexOf(tag, start + 1)) {
        const count = data.readUInt32LE(start + 4);
        if (count > 200000) continue;
        let end = start + 8;
        const rows = [];
        for (let i = 0; i < count; i++) {
            const stop = data.indexOf(0, end);
            if (stop < 0) break;
            rows.push(data.subarray(end, stop));
            end = stop + 1;
        }
        if (rows.length === count && data.toString("ascii", end, end + 4) === nextTag) return { start, end, rows };
    }
    throw new Error("Missing AIN string table " + tag);
}

function replace(data, tag, nextTag, transform) {
    const { start, end, rows } = locate(data, tag, nextTag);
    const output = transform(rows);
    const header = Buffer.alloc(8);
    header.write(tag);
    header.writeUInt32LE(output.length, 4);
    const zero = Buffer.alloc(1);
    return Buffer.concat([data.subarray(0, start), header, ...output.flatMap(row => [row, zero]), data.subarray(end)]);
}

function write(file, sourceHeader, data) {
    const compressed = zlib.deflateSync(data, { level: 9 });
    const header = Buffer.from(sourceHeader);
    header.writeUInt32LE(data.length, 8);
    header.writeUInt32LE(compressed.length, 12);
    fs.writeFileSync(file, Buffer.concat([header, compressed]));
}

function translate(row) {
    const match = /^( *)RQSV_UI_([A-Z]+)$/.exec(row.toString("ascii"));
    if (!match) return row;
    if (!labels[match[2]]) throw new Error("Missing label " + match[2]);
    return Buffer.concat([Buffer.from(match[1]), Buffer.from(labels[match[2]], "hex")]);
}

const [command, input, cleanFile, patchedFile, output] = process.argv.slice(2);
const original = unpack(input);
if (command === "prepare") {
    let data = replace(original.data, ...sections[0], rows => rows.map((row, i) => Buffer.from("RQSV_MSG_" + i)));
    data = replace(data, ...sections[1], rows => rows.map((row, i) => row.some(byte => byte >= 128) ? Buffer.from("RQSV_STR_" + i) : row));
    write(cleanFile, original.header, data);
} else if (command === "finish") {
    const clean = unpack(cleanFile).data;
    let patched = unpack(patchedFile).data;
    for (const [tag, next] of sections) {
        const before = locate(original.data, tag, next).rows;
        const sanitized = locate(clean, tag, next).rows;
        patched = replace(patched, tag, next, rows => {
            if (rows.length < before.length || before.length !== sanitized.length ||
                !sanitized.every((row, i) => row.equals(rows[i]))) throw new Error("Compiler changed original entries in " + tag);
            return before.concat(rows.slice(before.length).map(translate));
        });
    }
    if (patched.includes(Buffer.from("RQSV_UI_"))) throw new Error("Untranslated native menu text");
    write(output, original.header, patched);
} else {
    throw new Error("Expected prepare or finish");
}
