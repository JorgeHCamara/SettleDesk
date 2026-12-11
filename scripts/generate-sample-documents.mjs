// Generates the sample trade documents in samples/documents.
//
//   node scripts/generate-sample-documents.mjs
//
// No dependencies. The output is byte-for-byte repeatable (no timestamps, no random ids),
// so the committed PDFs only change when this script changes. All data is invented.
// The three CTR-1042 documents are the running example: canola from Moose Jaw to Vancouver.
// corrupt-invoice.pdf is the practice failure for incident INC-017.

import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const outputDirectory = join(dirname(fileURLToPath(import.meta.url)), '..', 'samples', 'documents');

/** Each document is a title and "Label: value" lines. The deterministic extractor reads these labels. */
const documents = [
  {
    file: 'bill-of-lading-BL-20417.pdf',
    title: 'BILL OF LADING',
    lines: [
      'Document No: BL-20417',
      'Contract Ref: CTR-1042',
      'Shipper: Wascana Plains Grain Co-operative',
      'Consignee: Harbour and Grain Terminals Ltd.',
      'Notify Party: Northshore Grain Brokerage',
      'Carrier: Bluewater Rail Logistics',
      'Train: QPR 418 West, 4 covered hopper cars',
      'Port of Loading: Moose Jaw',
      'Port of Discharge: Vancouver',
      'Shipped on Board: 2026-10-21',
      'Description of Goods: Canola, No. 1 Canada',
      'Quantity: 400 tonnes',
      'Gross Weight: 526,000.00 kg',
      'Net Weight: 400,000.00 kg',
      'Freight: Prepaid',
    ],
  },
  {
    file: 'commercial-invoice-INV-8841.pdf',
    title: 'COMMERCIAL INVOICE',
    lines: [
      'Invoice No: INV-8841',
      'Contract Ref: CTR-1042',
      'Seller: Wascana Plains Grain Co-operative',
      'Buyer: Harbour and Grain Terminals Ltd.',
      'Broker: Northshore Grain Brokerage',
      'Invoice Date: 2026-10-22',
      'Incoterm: CPT Vancouver',
      'Port of Loading: Moose Jaw',
      'Port of Discharge: Vancouver',
      'Description of Goods: Canola, No. 1 Canada',
      'Quantity: 400 tonnes',
      'Unit Price: CAD 720.00',
      'Grade: No. 1 Canada',
      'Dockage Allowance: 1.0 percent',
      'Total Amount: CAD 288,000.00',
      'Payment Terms: Net 30 days from invoice date',
    ],
  },
  {
    file: 'packing-list-PL-5530.pdf',
    title: 'PACKING LIST',
    lines: [
      'Packing List No: PL-5530',
      'Contract Ref: CTR-1042',
      'Shipper: Wascana Plains Grain Co-operative',
      'Consignee: Harbour and Grain Terminals Ltd.',
      'Packing Date: 2026-10-20',
      'Port of Loading: Moose Jaw',
      'Port of Discharge: Vancouver',
      'Description of Goods: Canola, No. 1 Canada',
      'Quantity: 400 tonnes',
      'Packaging: Bulk in 4 covered hopper cars',
      'Gross Weight: 526,000.00 kg',
      'Net Weight: 400,000.00 kg',
      'Marks and Numbers: QPRX 418201 to 418204',
    ],
  },
];

function escapePdfText(text) {
  return text.replace(/\\/g, '\\\\').replace(/\(/g, '\\(').replace(/\)/g, '\\)');
}

/** Builds a one-page PDF 1.4 file with uncompressed text in the standard Helvetica fonts. */
function buildPdf({ title, lines }) {
  const content = [
    `BT /F2 16 Tf 72 742 Td (${escapePdfText(title)}) Tj ET`,
    ...lines.map((line, index) => `BT /F1 11 Tf 72 ${704 - index * 20} Td (${escapePdfText(line)}) Tj ET`),
    'BT /F1 8 Tf 72 60 Td (SettleDesk sample document. All data is invented.) Tj ET',
  ].join('\n');

  const objects = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 6 0 R /Resources << /Font << /F1 4 0 R /F2 5 0 R >> >> >>',
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>',
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>',
    `<< /Length ${Buffer.byteLength(content, 'latin1')} >>\nstream\n${content}\nendstream`,
  ];

  let body = '%PDF-1.4\n';
  const offsets = [];
  objects.forEach((object, index) => {
    offsets.push(Buffer.byteLength(body, 'latin1'));
    body += `${index + 1} 0 obj\n${object}\nendobj\n`;
  });

  const xrefOffset = Buffer.byteLength(body, 'latin1');
  body += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
  for (const offset of offsets) {
    body += `${String(offset).padStart(10, '0')} 00000 n \n`;
  }
  body += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xrefOffset}\n%%EOF\n`;
  return Buffer.from(body, 'latin1');
}

/** A file that starts like a PDF and then turns into noise: no page tree, no xref, no trailer. */
function buildCorruptPdf() {
  const header = Buffer.from('%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n', 'latin1');
  const noise = Buffer.alloc(2048);
  let state = 17; // fixed seed, so the file is repeatable
  for (let index = 0; index < noise.length; index += 1) {
    state = (state * 1103515245 + 12345) % 2147483648;
    noise[index] = state % 256;
  }
  return Buffer.concat([header, noise]);
}

mkdirSync(outputDirectory, { recursive: true });
for (const document of documents) {
  writeFileSync(join(outputDirectory, document.file), buildPdf(document));
  console.log(`wrote samples/documents/${document.file}`);
}
writeFileSync(join(outputDirectory, 'corrupt-invoice.pdf'), buildCorruptPdf());
console.log('wrote samples/documents/corrupt-invoice.pdf');
