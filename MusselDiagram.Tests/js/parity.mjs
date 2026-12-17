import { readFileSync } from 'node:fs';
import { routeLink, toPath, checkConnection, formatNumber, searchTypes, DiagramTable, linePoints, pointAlong, previewBox, readingOrder } from '../../MusselDiagram/wwwroot/MusselDiagram.js';

const data = JSON.parse(readFileSync(process.argv[2], 'utf8'));
const table = new DiagramTable(data.table);
const schema = {
    list: data.schema.types,
    types: new Map(data.schema.types.map((t) => [t.name, t])),
    linkTypes: new Map(data.schema.linkTypes.map((t) => [t.name, t])),
    defaultLinkType: data.schema.defaultLinkType,
    reasons: data.schema.reasons,
};
const mismatches = [];
for (const item of data.routes) {
    const { link } = item;
    const points = routeLink(link, table.boxes.get(link.source), table.boxes.get(link.target), link.grid, link.flow ?? null);
    const actual = toPath(points, link.form, link.sourceCut, link.targetCut, link.radius);
    if (actual !== item.expected) {
        mismatches.push({ kind: 'route', item, actual });
    }
    const line = linePoints(points, link.form);
    for (const label of item.labels ?? []) {
        const at = pointAlong(line, label.placement, label.distance);
        const position = [at.x, at.y, at.tx, at.ty].map(formatNumber).join(',');
        if (position !== label.expected) {
            mismatches.push({ kind: 'label', item: { link, label }, actual: position });
        }
    }
}
for (const item of data.rules) {
    const actual = checkConnection(table, schema, item.source, item.target, item.linkType, null);
    if ((actual ?? null) !== (item.expected ?? null)) {
        mismatches.push({ kind: 'rule', item, actual });
    }
}
for (const item of data.numbers) {
    const actual = formatNumber(item.value);
    if (actual !== item.expected) {
        mismatches.push({ kind: 'number', item, actual });
    }
}
for (const item of data.searches ?? []) {
    const actual = searchTypes(schema.list.filter((t) => item.names.includes(t.name)), item.query).map((t) => t.name);
    if (JSON.stringify(actual) !== JSON.stringify(item.expected)) {
        mismatches.push({ kind: 'search', item, actual });
    }
}
for (const item of data.ends ?? []) {
    const actual = toPath(routeLink(item.link, item.source, item.target, item.link.grid, item.link.flow ?? null), item.link.form);
    if (actual !== item.expected) {
        mismatches.push({ kind: 'end', item, actual });
    }
}
for (const item of data.previews ?? []) {
    const box = previewBox(item.width, item.height);
    const actual = [box.x, box.y, box.w, box.h].map(formatNumber).join(',');
    if (actual !== item.expected) {
        mismatches.push({ kind: 'preview', item, actual });
    }
}
if (data.moves) {
    const moveTable = new DiagramTable(data.moves.table);
    for (const item of data.moves.cases) {
        const actual = [...moveTable.movingSet(item.roots)].filter((id) => moveTable.boxes.get(id)?.kind !== 'overlay').sort();
        if (JSON.stringify(actual) !== JSON.stringify(item.expected)) {
            mismatches.push({ kind: 'move', item, actual });
        }
    }
}
if (data.selects) {
    const selectTable = new DiagramTable(data.selects.table);
    for (const item of data.selects.cases) {
        const first = item.selection.find((id) => selectTable.boxes.has(id));
        const family = (name) => Boolean(first) && (selectTable.familyTarget(first, name) !== null);
        const ahead = (direction) => selectTable.neighborOf(item.selection, item.center, direction) !== null;
        const actual = { parent: family('SelectParent'), child: family('SelectFirstChild'), previous: family('SelectPreviousSibling'), next: family('SelectNextSibling'), left: ahead('left'), right: ahead('right'), up: ahead('up'), down: ahead('down') };
        if (JSON.stringify(actual) !== JSON.stringify(item.expected)) {
            mismatches.push({ kind: 'select', item, actual });
        }
    }
    for (const item of data.selects.readings) {
        const actual = readingOrder(item.items);
        if (JSON.stringify(actual) !== JSON.stringify(item.expected)) {
            mismatches.push({ kind: 'reading', item, actual });
        }
    }
}
console.log(JSON.stringify({ routes: data.routes.length, selects: (data.selects?.cases ?? []).length, readings: (data.selects?.readings ?? []).length, rules: data.rules.length, numbers: data.numbers.length, searches: (data.searches ?? []).length, previews: (data.previews ?? []).length, ends: (data.ends ?? []).length, moves: (data.moves?.cases ?? []).length, mismatches: mismatches.slice(0, 20) }));
process.exit(mismatches.length === 0 ? 0 : 1);
