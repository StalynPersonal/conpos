// Convierte un Markdown (subconjunto usado en los manuales) a .docx con docx-js.
// Uso: node md2docx.js <entrada.md> <salida.docx> "<Título del documento>"
const fs = require("fs");
const {
  Document, Packer, Paragraph, TextRun, HeadingLevel, Table, TableRow, TableCell,
  WidthType, BorderStyle, ShadingType, LevelFormat, AlignmentType,
} = require("docx");

const [, , inPath, outPath] = process.argv;
const src = fs.readFileSync(inPath, "utf8").replace(/\r\n/g, "\n");
const lines = src.split("\n");

// --- agrupar en bloques ---
const blocks = [];
let cur = [];
const flush = () => { if (cur.length) { blocks.push(cur); cur = []; } };
for (const raw of lines) {
  const line = raw.replace(/\s+$/, "");
  if (line.trim() === "") { flush(); continue; }
  if (/^#{1,6}\s/.test(line) || /^---+$/.test(line.trim())) { flush(); blocks.push([line]); continue; }
  cur.push(raw);
}
flush();

// --- inline: **negrita** y `código` ---
function parseInline(text, base = {}) {
  const runs = [];
  const re = /(\*\*([^*]+)\*\*|`([^`]+)`)/g;
  let last = 0, m;
  while ((m = re.exec(text)) !== null) {
    if (m.index > last) runs.push(new TextRun({ text: text.slice(last, m.index), ...base }));
    if (m[2] !== undefined) runs.push(new TextRun({ text: m[2], bold: true, ...base }));
    else runs.push(new TextRun({ text: m[3], font: "Consolas", ...base }));
    last = re.lastIndex;
  }
  if (last < text.length) runs.push(new TextRun({ text: text.slice(last), ...base }));
  if (!runs.length) runs.push(new TextRun({ text: "", ...base }));
  return runs;
}

const CONTENT_W = 9360; // Letter 12240 - 2*1440
const children = [];
const numConfigs = [];
let olCount = 0;

function renderTable(rows) {
  const grid = rows
    .filter((r) => !/^[\s|:\-]+$/.test(r)) // quita la fila separadora ---|---
    .map((r) => r.replace(/^\s*\|/, "").replace(/\|\s*$/, "").split("|").map((c) => c.trim()));
  if (!grid.length) return;
  const nCols = Math.max(...grid.map((r) => r.length));
  let widths;
  if (nCols === 2) widths = [2340, CONTENT_W - 2340];
  else { const w = Math.floor(CONTENT_W / nCols); widths = Array(nCols).fill(w); widths[nCols - 1] = CONTENT_W - w * (nCols - 1); }
  const trs = grid.map((cells, ri) => new TableRow({
    tableHeader: ri === 0,
    children: Array.from({ length: nCols }, (_, ci) => new TableCell({
      width: { size: widths[ci], type: WidthType.DXA },
      shading: ri === 0 ? { type: ShadingType.CLEAR, color: "auto", fill: "E7EEF5" } : undefined,
      margins: { top: 40, bottom: 40, left: 80, right: 80 },
      children: [new Paragraph({ children: parseInline(cells[ci] ?? "", ri === 0 ? { bold: true } : {}) })],
    })),
  }));
  children.push(new Table({ columnWidths: widths, width: { size: CONTENT_W, type: WidthType.DXA }, rows: trs }));
  children.push(new Paragraph({ text: "", spacing: { after: 80 } }));
}

for (const b of blocks) {
  const first = b[0].trim();

  if (/^#{1,6}\s/.test(first)) {
    const lvl = first.match(/^#+/)[0].length;
    const txt = first.replace(/^#+\s/, "");
    const map = { 1: HeadingLevel.TITLE, 2: HeadingLevel.HEADING_1, 3: HeadingLevel.HEADING_2, 4: HeadingLevel.HEADING_3 };
    children.push(new Paragraph({ heading: map[lvl] || HeadingLevel.HEADING_3, children: parseInline(txt) }));
    continue;
  }
  if (/^---+$/.test(first)) {
    children.push(new Paragraph({ spacing: { before: 60, after: 60 }, border: { bottom: { style: BorderStyle.SINGLE, size: 6, color: "BBBBBB" } }, children: [new TextRun("")] }));
    continue;
  }
  if (/^>\s?/.test(first)) {
    const txt = b.map((l) => l.replace(/^\s*>\s?/, "")).join(" ").trim();
    children.push(new Paragraph({
      indent: { left: 360 },
      spacing: { before: 60, after: 60 },
      border: { left: { style: BorderStyle.SINGLE, size: 18, color: "9DB8D2", space: 120 } },
      children: parseInline(txt, { italics: true }),
    }));
    continue;
  }
  if (/^\|/.test(first)) { renderTable(b); continue; }

  if (/^[-*]\s/.test(first)) {
    const items = [];
    for (const l of b) {
      if (/^\s*[-*]\s/.test(l)) items.push(l.replace(/^\s*[-*]\s/, "").trim());
      else if (items.length) items[items.length - 1] += " " + l.trim();
    }
    for (const it of items) children.push(new Paragraph({ numbering: { reference: "bullet", level: 0 }, spacing: { after: 40 }, children: parseInline(it) }));
    continue;
  }
  if (/^\d+\.\s/.test(first)) {
    const ref = "ol" + (olCount++);
    numConfigs.push({ reference: ref, levels: [{ level: 0, format: LevelFormat.DECIMAL, text: "%1.", alignment: AlignmentType.START, style: { paragraph: { indent: { left: 720, hanging: 360 } } } }] });
    const items = [];
    for (const l of b) {
      if (/^\s*\d+\.\s/.test(l)) items.push(l.replace(/^\s*\d+\.\s/, "").trim());
      else if (items.length) items[items.length - 1] += " " + l.trim();
    }
    for (const it of items) children.push(new Paragraph({ numbering: { reference: ref, level: 0 }, spacing: { after: 40 }, children: parseInline(it) }));
    continue;
  }
  // párrafo
  const txt = b.map((l) => l.trim()).join(" ");
  children.push(new Paragraph({ spacing: { after: 120 }, children: parseInline(txt) }));
}

numConfigs.push({ reference: "bullet", levels: [{ level: 0, format: LevelFormat.BULLET, text: "•", alignment: AlignmentType.START, style: { paragraph: { indent: { left: 720, hanging: 360 } } } }] });

const doc = new Document({
  numbering: { config: numConfigs },
  styles: {
    default: {
      document: { run: { font: "Calibri", size: 22 }, paragraph: { spacing: { line: 276 } } },
      title: { run: { font: "Calibri", size: 40, bold: true, color: "1F3864" }, paragraph: { spacing: { before: 0, after: 240 }, keepNext: true } },
      heading1: { run: { font: "Calibri", size: 30, bold: true, color: "2E5496" }, paragraph: { spacing: { before: 280, after: 120 }, keepNext: true } },
      heading2: { run: { font: "Calibri", size: 25, bold: true, color: "2E5496" }, paragraph: { spacing: { before: 200, after: 80 }, keepNext: true } },
      heading3: { run: { font: "Calibri", size: 23, bold: true, color: "44546A" }, paragraph: { spacing: { before: 160, after: 60 }, keepNext: true } },
    },
  },
  sections: [{
    properties: { page: { size: { width: 12240, height: 15840 }, margin: { top: 1440, bottom: 1440, left: 1440, right: 1440 } } },
    children,
  }],
});

Packer.toBuffer(doc).then((buf) => { fs.writeFileSync(outPath, buf); console.log("OK " + outPath + " (" + buf.length + " bytes)"); });
