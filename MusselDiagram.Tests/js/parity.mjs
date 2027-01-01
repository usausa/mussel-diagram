import { readFileSync } from 'node:fs';
import { DiagramController, nearestPorts, routeLink, fitRoute, segmentsOfRoute, moveSegment, moveBend, toPath, checkConnection, formatNumber, searchTypes, DiagramTable, resizeEdges, limitResize, aspectAxis, aspectResize, linePoints, pointAlong, previewBox, previewRadius, readingOrder } from '../../MusselDiagram/wwwroot/MusselDiagram.js';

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
for (const item of [...(data.ends ?? []), ...(data.lanes ?? [])]) {
    const actual = toPath(routeLink(item.link, item.source, item.target, item.link.grid, item.link.flow ?? null), item.link.form);
    if (actual !== item.expected) {
        mismatches.push({ kind: 'end', item, actual });
    }
}
let edits = 0;
for (const item of data.handmade ?? []) {
    const endOf = (box, id, former) => ({ box, port: box.ports?.find((port) => port.id === id), former });
    const ends = [endOf(item.source, item.sourcePort, item.formerSource), endOf(item.target, item.targetPort, item.formerTarget)];
    const route = fitRoute(item.route, ...ends, item.form);
    const actual = route ? toPath(route, item.form) : 'none';
    if (actual !== item.expected) {
        mismatches.push({ kind: 'handmade', item, actual });
    }
    const places = [-200, -33.5, 7, 60];
    const edited = !route ? [] : (item.form === 'straight'
        ? route.slice(1).flatMap((point, i) => places.flatMap((d) => [true, false].filter((added) => added || (i > 0)).map((added) => moveBend(route, i, added, d === 7 ? null : { x: route[i].x + d, y: point.y - (d / 2) }, ...ends))))
        : segmentsOfRoute(route).flatMap(({ at }, i) => places.map((d) => moveSegment(route, i, at + d, ...ends, 20)))).filter((points) => points !== null);
    for (const points of edited) {
        edits++;
        const again = fitRoute(points, ...ends.map((end) => ({ ...end, former: end.box })), item.form);
        if (toPath(again ?? [], item.form) !== toPath(points, item.form)) {
            mismatches.push({ kind: 'edit', item, edited: toPath(points, item.form), actual: again && toPath(again, item.form) });
        }
    }
}
if (data.drawn) {
    const drawnTable = new DiagramTable(data.drawn.table);
    for (const item of data.drawn.links) {
        const link = drawnTable.links.get(item.id);
        const actual = toPath(routeLink(link, drawnTable.boxes.get(link.sourceGroup ?? link.sourceBand ?? link.source), drawnTable.boxes.get(link.targetGroup ?? link.targetBand ?? link.target)), link.form);
        if (actual !== item.expected) {
            mismatches.push({ kind: 'drawn', item, link, actual });
        }
    }
}
for (const item of data.previews ?? []) {
    const box = previewBox(item.width, item.height);
    const radii = [3, 100].map((radius) => previewRadius(radius, item.width, item.height));
    const actual = [box.x, box.y, box.w, box.h, ...radii].map(formatNumber).join(',');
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
if (data.switches) {
    const switchSchema = { types: new Map(data.switches.schema.types.map((type) => [type.name, type])), linkTypes: new Map(data.switches.schema.linkTypes.map((type) => [type.name, type])) };
    for (const item of data.switches.cases) {
        const switchTable = new DiagramTable(item.table);
        const link = switchTable.links.get('ab');
        const boxOf = (id) => ({ ...switchTable.boxes.get(id), ...item.moved[id] });
        const ports = link.switches ? nearestPorts(switchTable, switchSchema, link, boxOf(link.source), boxOf(link.target)) : null;
        const actual = `${ports ? ports.sourcePort : link.sourcePort ?? null} ${ports ? ports.targetPort : link.targetPort ?? null}`;
        if (actual !== item.expected) {
            mismatches.push({ kind: 'switch', item, actual });
        }
    }
}
for (const { steps } of data.views ?? []) {
    const viewTable = new DiagramTable({ version: 0, boxes: [], links: [] });
    const controller = Object.assign(Object.create(DiagramController.prototype), { table: viewTable, schema: { types: new Map([['box', { attachable: true }]]) }, options: {}, snapLines: () => null });
    for (const step of steps) {
        for (const { table: whole, changes } of step.sent) {
            if (whole) {
                viewTable.set(whole);
            } else {
                viewTable.apply(changes);
            }
        }
        for (const item of step.cases) {
            const moving = viewTable.movingSet(item.roots);
            const actual = {
                moving: [...moving].filter((id) => viewTable.boxes.get(id)?.kind !== 'overlay').sort(),
                frames: [...moving].filter((id) => viewTable.boxes.get(id)?.kind === 'overlay').sort(),
                linked: item.expected.linked === null ? null : ((viewTable.linksOf(moving).size > 0) || Boolean(viewTable.boxes.get(item.roots[0]).hiddenLinks)),
                attachable: item.expected.attachable === null ? null : controller.moveBasis(item.roots, moving, item.roots[0]).attachable,
                movers: item.expected.movers && item.roots.filter((id) => !controller.treeCovered(id, new Set(item.roots))),
            };
            if (JSON.stringify(actual) !== JSON.stringify(item.expected)) {
                mismatches.push({ kind: 'follow', item, actual, step: step.name });
            }
        }
    }
}
const sizes = (data.sizes ?? []).map(({ box, handle, dx, dy, shift, limits }) => {
    const edges = resizeEdges(box, handle, dx, dy);
    const { x, y, w, h } = shift ? aspectResize(box, handle, edges, limits, aspectAxis(box, handle, edges)) : limitResize(edges, handle, limits);
    return [x, y, w, h];
});
console.log(JSON.stringify({ sizes, routes: data.routes.length, selects: (data.selects?.cases ?? []).length, readings: (data.selects?.readings ?? []).length, rules: data.rules.length, numbers: data.numbers.length, searches: (data.searches ?? []).length, previews: (data.previews ?? []).length, ends: (data.ends ?? []).length, lanes: (data.lanes ?? []).length, handmade: (data.handmade ?? []).length, edits, drawn: (data.drawn?.links ?? []).length, moves: (data.moves?.cases ?? []).length, mismatches: mismatches.slice(0, 20) }));
process.exit(mismatches.length === 0 ? 0 : 1);
