import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
    wrapLabel, firstLineOffset, zoomAround, limitFactor, fitView, roundZoom, limitView, wheelDelta, wheelAction, routeLink, toPath, DiagramTable, elementBounds,
    collectLines, snapAxis, matchingLines, gridSnap, gridAnchor, keyStep, readingOrder, neighborInDirection, revealShift, followShift, aimAxis, startLongPress, typedCharacter, typingState, gridMiddle, gridTile, dashPeriod, pagePath, resizeEdges, limitResize, moveLock, axisLock, aspectAxis, aspectResize, checkConnection, linkBetween, canNest, searchTypes, recentFirst, placeBeside,
    keyName, nextZoom, stackOffsets, restore, restoreTexts, applyEntry, writeAttribute, changedSelection, scrollToShow, keepWritten, settleWritten, revertSaved, markWritten, restoreUnchanged, firstById, commandKey,
    canDrawAt, embedImages, linePoints, pointAlong, linkLabelOffset, linkBadgeStart, routePoints, translateOf, nearestAlong, labelAlong,
    isMenuKey, isTextField, scrollsPage, screenRect, clipRect, barPlacement, nearestOnFrame, attachmentPoint, previewBox, previewRadius, exportArea, isOutside, contentSize, fitMessages,
    parseColor, hexColor, exportPaint, exportOpacity, pathSegments, transformPath, composeView, glideView, scrollBarSpan, minimapBounds, fitMinimap, minimapPaint, nextLoop,
    fitRoute, segmentsOfRoute, moveSegment, moveBend, besideBend, angledBend, groupEnds, nearestPorts, cornersOf, handlePlace, resizePlaces, keepsTool, currentTool, itemType, samePlacement, placementAnchor, canNestAll, canHold, isFull, previewSize, previewPosition, cleanExport, editedText, externalKinds, externalUrl, externalContent, addressOf, clipboardContent, copiedElements, openClipboardWrite, dropEffectOf, DiagramController, DragSource,
} from '../../MusselDiagram/wwwroot/MusselDiagram.js';

const measure = (text) => [...text].length * 10;

const fakeElement = (attributes) => ({
    attributes: new Map(attributes),
    getAttribute(name) { return this.attributes.get(name) ?? null; },
    setAttribute(name, value) { this.attributes.set(name, String(value)); },
    removeAttribute(name) { this.attributes.delete(name); },
});

test('labels break at word boundaries', () => {
    assert.deepEqual(wrapLabel('Amazon EC2 instance', 100, 0, measure), { lines: ['Amazon EC2', 'instance'], truncated: false });
});

test('a word to keep with the next word does not end a line', () => {
    assert.deepEqual(wrapLabel('Use Amazon Simple', 140, 0, measure).lines, ['Use Amazon', 'Simple']);
    assert.deepEqual(wrapLabel('Use Amazon Simple', 140, 0, measure, ['Amazon']).lines, ['Use', 'Amazon Simple']);
});

test('a word to keep breaks from the next word only when the two never fit on a line', () => {
    assert.deepEqual(wrapLabel('Use Amazon Simple', 100, 0, measure, ['Amazon']).lines, ['Use Amazon', 'Simple']);
});

test('a no-break space does not break a line', () => {
    const nbsp = String.fromCharCode(0xA0);
    assert.deepEqual(wrapLabel(`Use Amazon${nbsp}Simple`, 140, 0, measure).lines, ['Use', `Amazon${nbsp}Simple`]);
});

test('a word longer than the width breaks between characters', () => {
    assert.deepEqual(wrapLabel('abcdefghijklmnop', 50, 0, measure).lines, ['abcde', 'fghij', 'klmno', 'p']);
});

test('a line does not start with a closing punctuation mark', () => {
    const { lines } = wrapLabel('東京リージョン、大阪リージョン', 70, 0, measure);
    assert.ok(lines.length >= 2);
    assert.ok(lines.every((line) => !line.startsWith('、')));
    assert.equal(lines.join(''), '東京リージョン、大阪リージョン');
});

test('a line does not start with full-width punctuation or closing quotes', () => {
    for (const mark of ['！', '？', '：', '；', '］', '”', '’']) {
        assert.deepEqual(wrapLabel(`あいう${mark}えお`, 30, 0, measure).lines, [`あいう${mark}`, 'えお']);
    }
});

test('a line does not end with an opening bracket', () => {
    for (const mark of ['(', '[', '{', '「', '『', '（', '【', '〈', '《', '〔', '｛', '［', '“', '‘']) {
        assert.deepEqual(wrapLabel(`あいう${mark}えお`, 40, 0, measure).lines, ['あいう', `${mark}えお`]);
    }
    assert.deepEqual(wrapLabel('abc (def)', 50, 0, measure).lines, ['abc', '(def)']);
    assert.deepEqual(wrapLabel('ab (cdefgh', 50, 0, measure).lines, ['ab', '(cdef', 'gh']);
});

test('line breaks in the text are kept', () => {
    assert.deepEqual(wrapLabel('a\nb', 100, 0, measure).lines, ['a', 'b']);
    assert.deepEqual(wrapLabel('a\r\n\r\nb', 100, 0, measure).lines, ['a', '', 'b']);
});

test('lines over the limit end with an ellipsis', () => {
    assert.deepEqual(wrapLabel('Amazon EC2 instance web server', 100, 2, measure), { lines: ['Amazon EC2', 'instance…'], truncated: true });
});

test('slots in the same placement are stacked in the declared order', () => {
    const round = (values) => values.map((x) => Math.round(x * 100) / 100);
    assert.deepEqual(round(stackOffsets([{ lines: 1, size: 12, valign: 'middle' }, { lines: 1, size: 12, valign: 'middle' }])), [-3, 11.4]);
    assert.deepEqual(round(stackOffsets([{ lines: 2, size: 10, valign: 'top' }, { lines: 1, size: 12, valign: 'top' }])), [8, 33.6]);
    assert.deepEqual(round(stackOffsets([{ lines: 1, size: 10, valign: 'bottom' }, { lines: 2, size: 10, valign: 'bottom' }])), [-26, -14]);
    assert.deepEqual(round(stackOffsets([{ lines: 3, size: 12, valign: 'middle' }])), [12 * firstLineOffset(3, 'middle')].map((x) => Math.round(x * 100) / 100));
});

test('the first line is placed by the vertical alignment', () => {
    assert.equal(firstLineOffset(1, 'top'), 0.8);
    assert.equal(firstLineOffset(1, 'middle'), 0.35);
    assert.equal(firstLineOffset(2, 'bottom'), -1.4);
});

test('zooming keeps the point under the pointer still', () => {
    const view = zoomAround({ x: 100, y: 50, zoom: 1 }, 2, { x: 300, y: 250 });
    assert.deepEqual(view, { x: -100, y: -150, zoom: 2 });
    const world = { x: (300 - 100) / 1, y: (250 - 50) / 1 };
    assert.equal((world.x * view.zoom) + view.x, 300);
    assert.equal((world.y * view.zoom) + view.y, 250);
});

test('the zoom stays within its limits', () => {
    assert.equal(limitFactor(4, 4, 0.05, 8), 2);
    assert.equal(limitFactor(0.1, 0.1, 0.05, 8), 0.5);
    assert.equal(limitFactor(1, 1.5, 0.05, 8), 1.5);
});

test('fitting centers the bounds on a 1% grid', () => {
    const view = fitView({ x: 100, y: 100, width: 1000, height: 500 }, 800, 600, 20, 0.05, 8);
    assert.equal(view.zoom, 0.76);
    assert.equal(view.x, 400 - (600 * 0.76));
    assert.equal(view.y, 300 - (350 * 0.76));
});

test('wheel zoom ends on a 1% grid around the pointer', () => {
    const view = roundZoom({ x: 0, y: 0, zoom: 1.23456 }, { x: 0, y: 0 }, 0.05, 8);
    assert.equal(view.zoom, 1.23);
});

test('rounding the zoom stays inside the limits', () => {
    const point = { x: 0, y: 0 };
    assert.ok(Math.abs(roundZoom({ x: 0, y: 0, zoom: 1 / 3 }, point, 1 / 3, 8).zoom - (1 / 3)) < 1e-12);
    assert.ok(Math.abs(roundZoom({ x: 0, y: 0, zoom: 7.996 }, point, 0.05, 7.995).zoom - 7.995) < 1e-12);
});

test('zooms below 5% are not rounded to a grid', () => {
    const point = { x: 0, y: 0 };
    const tick = Math.exp(0.15);
    assert.ok(Math.abs(roundZoom({ x: 0, y: 0, zoom: 0.03 * tick }, point, 0.001, 8).zoom - (0.03 * tick)) < 1e-12);
    assert.ok(Math.abs(roundZoom({ x: 0, y: 0, zoom: 0.003 }, point, 0.001, 8).zoom - 0.003) < 1e-12);
    assert.ok(Math.abs(roundZoom({ x: 0, y: 0, zoom: 0.004 }, point, 0, 8).zoom - 0.004) < 1e-12);
    assert.ok(Math.abs(nextZoom(0.05, -1, 0.001, 8) - (0.05 / 1.2)) < 1e-12);
    assert.ok(Math.abs(nextZoom(0.02, 1, 0.001, 8) - 0.024) < 1e-12);
    assert.equal(nextZoom(0.045, 1, 0.001, 8), 0.05);
    assert.ok(Math.abs(fitView({ x: 0, y: 0, width: 304000, height: 100000 }, 800, 600, 20, 0.001, 8).zoom - 0.0025) < 1e-12);
});

test('wheel deltas in lines and pages become pixels', () => {
    assert.deepEqual(wheelDelta({ deltaMode: 0, deltaX: 3, deltaY: 5 }, 600), { x: 3, y: 5 });
    assert.deepEqual(wheelDelta({ deltaMode: 1, deltaX: 0, deltaY: 3 }, 600), { x: 0, y: 48 });
    assert.deepEqual(wheelDelta({ deltaMode: 2, deltaX: 0, deltaY: 1 }, 600), { x: 0, y: 600 });
});

test('the wheel is left to the page when the diagram does not pan or zoom', () => {
    const still = { wheelMode: 'pan', panEnabled: false, zoomEnabled: false };
    assert.equal(wheelAction({}, still), null);
    assert.equal(wheelAction({ ctrlKey: true }, still), null);
    assert.equal(wheelAction({}, { ...still, panEnabled: true }), 'pan');
    assert.equal(wheelAction({ ctrlKey: true }, { ...still, zoomEnabled: true }), 'zoom');
    assert.equal(wheelAction({}, { ...still, wheelMode: 'zoom', zoomEnabled: true }), 'zoom');
});

const box = (id, x, y, ports) => ({ id, kind: 'node', x, y, w: 100, h: 50, ports });
const service = (id, x, y) => box(id, x, y, [
    { id: 'in', side: 'left', ratio: 0.5, offset: 0 },
    { id: 'out', side: 'right', ratio: 0.5, offset: 0 },
    { id: 'top', side: 'top', ratio: 0.25, offset: 0 },
]);

test('links are routed the same way as in C#', () => {
    const link = (source, target, sourcePort, targetPort) => ({ source, target, sourcePort, targetPort, stub: 20, form: 'orthogonal' });
    assert.equal(toPath(routeLink(link('a', 'b'), box('a', 0, 0), box('b', 300, 0))), 'M100,25L300,25');
    assert.equal(toPath(routeLink(link('a', 'c'), box('a', 0, 0), box('c', 0, 300))), 'M50,50L50,300');
    assert.equal(toPath(routeLink(link('a', 'b', 'out', 'in'), service('a', 0, 0), service('b', 300, 100))), 'M100,25L200,25L200,125L300,125');
    assert.equal(toPath(routeLink(link('a', 'c', 'out', 'top'), service('a', 0, 0), service('c', 300, 400))), 'M100,25L325,25L325,400');
    assert.equal(toPath(routeLink({ ...link('a', 'b'), form: 'straight' }, box('a', 0, 0), box('b', 300, 150))), 'M100,50L300,150');
    assert.equal(toPath(routeLink({ ...link('a', 'b'), form: 'curved' }, box('a', 0, 0), box('b', 400, 0)), 'curved'), 'M100,25C250,25 250,25 400,25');
    assert.equal(toPath(routeLink(link('a', 'b'), box('a', 0, 0), box('b', 300, 0)), 'orthogonal', 10, 10), 'M110,25L290,25');
    assert.equal(toPath(routeLink(link('a', 'b'), box('a', 0, 0), box('b', 403, 100), 10)), 'M100,25L250,25L250,125L403,125');
    assert.equal(toPath(routeLink(link('a', 'b'), box('a', 0, 0), box('b', 403, 100))), 'M100,25L251.5,25L251.5,125L403,125');
});

test('parallel links part with a square step where the end leaves no way out', () => {
    const lane = { reversed: false, ends: [[null, 'out'], [null, 'out']], width: 0, height: 0 };
    const target = { ...service('b', 100, 10), w: 90, h: 20 };
    const route = (index) => toPath(routeLink({ targetPort: 'out', stub: 20, form: 'orthogonal', lane: { ...lane, index } }, { ...box('a', 30, 0), w: 40, h: 40 }, target));
    assert.equal(route(0), 'M70,15L170,15L170,20L190,20');
    assert.equal(route(1), 'M70,25L170,25L170,20L190,20');
});

test('an orthogonal link between sides that overlap runs straight at their shared middle', () => {
    const link = { stub: 20, form: 'orthogonal' };
    const sized = (id, x, y, w, h) => ({ ...box(id, x, y), w, h });
    const route = (target, grid) => toPath(routeLink(link, sized('a', 0, 0, 100, 50), target, grid));
    assert.equal(route(sized('b', 300, 18, 100, 50)), 'M100,34L300,34');
    assert.equal(route(sized('b', 300, 18, 100, 50), 10), 'M100,30L300,30');
    assert.equal(route(sized('b', 300, 12, 100, 33), 10), 'M100,28.5L300,28.5');
    assert.equal(route(sized('b', 300, 40, 100, 50)), 'M100,45L300,45');
    assert.equal(route(sized('b', 300, 41, 100, 50)), 'M100,25L200,25L200,66L300,66');
    assert.equal(route(sized('b', -300, 200, 500, 50)), 'M50,50L50,200');
    assert.equal(route(sized('b', 60, 30, 100, 50)), 'M100,25L80,25L80,55L60,55');
});

test('an orthogonal link to a port that faces it runs straight and to another port keeps the middle', () => {
    const link = { stub: 20, form: 'orthogonal', targetPort: 'in' };
    assert.equal(toPath(routeLink(link, box('a', 0, 0), service('b', 300, 15))), 'M100,40L300,40');
    assert.equal(toPath(routeLink(link, box('a', 0, 0), service('b', 300, 30))), 'M100,25L200,25L200,55L300,55');
    assert.equal(toPath(routeLink({ ...link, targetPort: 'top' }, box('a', 0, 0), service('b', 60, 200))), 'M85,50L85,200');
});

test('parallel links without any room are laid like a single link', () => {
    const tiny = (id, x) => ({ ...box(id, x, 0), w: 10, h: 10 });
    const lane = { reversed: false, ends: [[null, null], [null, null]], width: 0, height: 0 };
    for (const index of [0, 1]) {
        assert.deepEqual(routeLink({ stub: 0, form: 'orthogonal', lane: { ...lane, index } }, tiny('a', 0), tiny('b', 10)), [{ x: 10, y: 5 }]);
    }
});

test('a new loop takes the corner with the fewest loops and then the one nearest its port', () => {
    const loop = (source, side, step = 10) => ({ source, target: source, loop: { side, lap: 0, step } });
    const port = (side, ratio) => ({ id: 'port', side, ratio, offset: 0 });
    const next = (links, end) => nextLoop(links, box('a', 0, 0), end);
    assert.deepEqual(next([]), { side: 'top', lap: 0, step: 10 });
    assert.deepEqual(next([loop('a', 'top', 24)]), { side: 'right', lap: 0, step: 24 });
    assert.deepEqual(next(['top', 'right', 'bottom', 'left'].map((side) => loop('a', side))), { side: 'top', lap: 1, step: 10 });
    assert.deepEqual(next([loop('b', 'top'), { source: 'a', target: 'b' }]), { side: 'top', lap: 0, step: 10 });
    assert.deepEqual(next([{ ...loop('hidden', 'top'), sourceBand: 'a', targetBand: 'a' }]), { side: 'right', lap: 0, step: 10 });
    const corners = [['top', 0.2, 'left'], ['top', 0.8, 'top'], ['right', 0.2, 'top'], ['right', 0.8, 'right'], ['bottom', 0.8, 'right'], ['bottom', 0.2, 'bottom'], ['left', 0.8, 'bottom'], ['left', 0.2, 'left']];
    for (const [side, ratio, corner] of corners) {
        assert.equal(next([], port(side, ratio)).side, corner, `${side} ${ratio}`);
    }
    assert.deepEqual(next([loop('a', 'top')], port('right', 0.2)), { side: 'right', lap: 0, step: 10 });
});

const routeOf = (...places) => places.map(([x, y]) => ({ x, y }));
const still = (element, port) => ({ box: element, port: element.ports?.find((x) => x.id === port), former: element });
const pathOf = (points, form) => (points ? toPath(points, form) : null);

test('a hand-made route follows the element that moves and keeps the rest', () => {
    const route = routeOf([100, 25], [180, 25], [180, 225], [300, 225]);
    const [a, b] = [box('a', 0, 0), box('b', 300, 200)];
    const fit = (source, target, points = route) => pathOf(fitRoute(points, { box: source, former: a }, { box: target, former: b }, 'orthogonal'));
    assert.equal(fit(a, b), 'M100,25L180,25L180,225L300,225');
    assert.equal(fit(a, { ...b, x: 350, y: 230 }), 'M100,25L180,25L180,255L350,255');
    assert.equal(fit({ ...a, x: 40, y: -30 }, b), 'M140,-5L180,-5L180,225L300,225');
    assert.equal(fit({ ...a, x: 15, y: 40 }, { ...b, x: 315, y: 240 }), 'M115,65L195,65L195,265L315,265');
    assert.equal(fit(a, { ...b, h: 200 }), 'M100,25L180,25L180,300L300,300');
    assert.equal(fit(a, { ...b, x: 50 }), 'M100,25L180,25L180,225L150,225');
    assert.equal(fit({ ...a, x: 130 }, b), 'M180,50L180,225L300,225');
    assert.equal(fit(a, b, routeOf([100, 25], [110, 25], [110, 225], [300, 225])), 'M100,25L110,25L110,225L300,225');
    assert.equal(fit(a, b, routeOf([0, 25], [-10, 25], [-10, 225], [300, 225])), 'M0,25L-10,25L-10,225L300,225');
    const named = { ...a, labels: [{ side: 'right', from: -10, to: 10, far: 70 }] };
    assert.equal(fit(named, b), 'M170,25L180,25L180,225L300,225');
    assert.equal(fit(named, b, routeOf([100, 25], [179, 25], [179, 225], [300, 225])), 'M100,25L179,25L179,225L300,225');
    assert.equal(pathOf(fitRoute(route, still(a), { box: { ...b, y: 400, h: 100 }, former: null }, 'orthogonal')), 'M100,25L180,25L180,450L300,450');
    assert.equal(fit(a, b, routeOf([100, 25], [100, 25])), null);
    assert.equal(fit(a, b, []), null);
    assert.equal(fitRoute(route, still(a), still(b), 'curved'), null);
});

test('a hand-made route of a straight link keeps its bends and aims its ends at them', () => {
    const [a, b] = [box('a', 0, 0), box('b', 300, 200)];
    const fit = (points, source = a, target = b) => pathOf(fitRoute(points, { box: source, former: a }, { box: target, former: b }, 'straight'), 'straight');
    const route = routeOf([0, 0], [200, 25], [200, 225], [0, 0]);
    assert.equal(fit(route), 'M100,25L200,25L200,225L300,225');
    assert.equal(fit(route, a, { ...b, y: 300 }), 'M100,25L200,25L200,225L312.5,300');
    assert.equal(fit(route, { ...a, y: 30 }, { ...b, y: 230 }), 'M100,55L200,55L200,255L300,255');
    assert.equal(fit(routeOf([0, 0], [50, 25], [200, 225], [0, 0])), 'M68.75,50L200,225L300,225');
    assert.equal(fit(routeOf([0, 0], [110, 25], [200, 225], [0, 0])), 'M100,25L110,25L200,225L300,225');
    const named = { ...a, labels: [{ side: 'right', from: -10, to: 10, far: 70 }] };
    assert.equal(fit(routeOf([0, 0], [180, 25], [200, 225], [0, 0]), named), 'M170,25L180,25L200,225L300,225');
    assert.equal(fit(routeOf([0, 0], [105, 25], [0, 0])), null);
    assert.equal(fit(routeOf([0, 0], [0, 0])), null);
});

test('the segments of a route are told with their places, bends without length left out', () => {
    assert.deepEqual(segmentsOfRoute(routeOf([0, 5], [40, 5], [40, 80], [90, 80])), [
        { horizontal: true, at: 5, from: { x: 0, y: 5 }, to: { x: 40, y: 5 } },
        { horizontal: false, at: 40, from: { x: 40, y: 5 }, to: { x: 40, y: 80 } },
        { horizontal: true, at: 80, from: { x: 40, y: 80 }, to: { x: 90, y: 80 } },
    ]);
    assert.deepEqual(segmentsOfRoute(routeOf([0, 5], [40, 5], [40, 5], [90, 5])), [{ horizontal: true, at: 5, from: { x: 0, y: 5 }, to: { x: 90, y: 5 } }]);
});

test('a segment moves in parallel and joins the segment it meets', () => {
    const [a, b] = [box('a', 0, 0), box('b', 300, 200)];
    const move = (points, index, at) => pathOf(moveSegment(points, index, at, still(a), still(b), 20));
    const route = routeOf([100, 25], [140, 25], [140, 120], [220, 120], [220, 225], [300, 225]);
    assert.equal(move(route, 1, 160), 'M100,25L160,25L160,120L220,120L220,225L300,225');
    assert.equal(move(route, 2, 90), 'M100,25L140,25L140,90L220,90L220,225L300,225');
    assert.equal(move(route, 2, 25), 'M100,25L220,25L220,225L300,225');
    assert.equal(move(route, 1, 220), 'M100,25L220,25L220,225L300,225');
    assert.equal(move(route, 1, 50), 'M50,50L50,120L220,120L220,225L300,225');
    assert.equal(move(route, 0, 40), 'M100,40L140,40L140,120L220,120L220,225L300,225');
});

test('a segment that leaves its element or port is tied to it with a step', () => {
    const [a, b] = [box('a', 0, 0), box('b', 300, 200)];
    const route = routeOf([100, 25], [180, 25], [180, 225], [300, 225]);
    assert.equal(pathOf(moveSegment(route, 0, 120, still(a), still(b), 20)), 'M100,25L120,25L120,120L180,120L180,225L300,225');
    assert.equal(pathOf(moveSegment(route, 0, 120, still(a), still(b), 60)), 'M100,25L140,25L140,120L180,120L180,225L300,225');
    assert.equal(pathOf(moveSegment(route, 2, 150, still(a), still(b), 20)), 'M100,25L180,25L180,150L280,150L280,225L300,225');
    const [c, d] = [service('c', 0, 0), service('d', 300, 200)];
    assert.equal(pathOf(moveSegment(route, 0, 40, still(c, 'out'), still(d, 'in'), 20)), 'M100,25L120,25L120,40L180,40L180,225L300,225');
    assert.equal(pathOf(moveSegment(route, 0, 25, still(c, 'out'), still(d, 'in'), 20)), 'M100,25L180,25L180,225L300,225');
    assert.equal(pathOf(moveSegment(route, 0, -25, still(c, 'out'), still(d, 'in'), 20)), 'M100,25L120,25L120,-25L180,-25L180,225L300,225');
    const line = (target) => pathOf(moveSegment(routeOf([100, 25], [target, 25]), 0, 120, still(a), still(box('b', target, 0)), 20));
    assert.equal(line(300), 'M100,25L120,25L120,120L280,120L280,25L300,25');
    assert.equal(line(136), 'M100,25L112,25L112,120L124,120L124,25L136,25');
    assert.equal(moveSegment(routeOf([100, 25], [40, 25]), 0, 25, still(a), still({ ...box('b', 40, 10), w: 30, h: 30 }), 20), null);
});

test('a bend is moved, added and removed, and a route without bends is automatic', () => {
    const ends = [still(box('a', 0, 0)), still(box('b', 300, 200))];
    const route = routeOf([100, 25], [200, 25], [200, 225], [300, 225]);
    const move = (index, added, at) => pathOf(moveBend(route, index, added, at && { x: at[0], y: at[1] }, ...ends), 'straight');
    assert.equal(move(1, false, [250, 25]), 'M100,25L250,25L200,225L300,225');
    assert.equal(move(1, true, [160, 125]), 'M100,25L200,25L160,125L200,225L300,225');
    assert.equal(move(1, false, null), 'M68.75,50L200,225L300,225');
    assert.equal(moveBend(routeOf([100, 25], [200, 25], [300, 225]), 1, false, null, ...ends), null);
    assert.deepEqual(besideBend(route, 1, false, ...ends), routeOf([50, 25], [200, 225]));
    assert.deepEqual(besideBend(route, 2, false, ...ends), routeOf([200, 25], [350, 225]));
    assert.deepEqual(besideBend(route, 1, true, ...ends), routeOf([200, 25], [200, 225]));
    assert.deepEqual(besideBend(route, 0, true, still(service('a', 0, 0), 'out'), ends[1]), routeOf([100, 25], [200, 25]));
});

test('a bend with Shift lines up with the points beside it every 45 degrees', () => {
    const beside = [{ x: 50, y: 25 }, { x: 350, y: 225 }];
    const place = (x, y, tolerance = 6, grid = 10) => {
        const { x: left, y: top } = angledBend(beside, { x, y }, tolerance, (value) => gridSnap(value, grid));
        return [left, top];
    };
    assert.deepEqual(place(148, 226), [150, 225]);
    assert.deepEqual(place(152, 120), [150, 125]);
    assert.deepEqual(place(201, 32), [200, 25]);
    assert.deepEqual(place(47, 131), [50, 130]);
    assert.deepEqual(place(121, 101), [120, 95]);
    assert.deepEqual(place(121, -40), [120, -45]);
    assert.deepEqual(place(347, 28), [350, 25]);
    assert.deepEqual(place(253, 218, 12), [250, 225]);
    assert.deepEqual(angledBend(beside, { x: 121, y: 101 }, 6, (value) => value), { x: 123.5, y: 98.5 });
    assert.deepEqual(angledBend([beside[0], beside[0]], { x: 121, y: 28 }, 6, (value) => value), { x: 121, y: 25 });
    assert.deepEqual(angledBend(beside, { x: 53, y: 26 }, 6, (value) => value), { x: 53, y: 25 });
    assert.deepEqual(angledBend(beside, { x: 121.004, y: 101 }, 6, (value) => value), { x: 123.5, y: 98.5 });
    assert.deepEqual(angledBend([{ x: 50.123, y: 25 }, beside[1]], { x: 250, y: 225 }, 6, (value) => value), { x: 250.12, y: 225 });
    assert.deepEqual(angledBend([{ x: 50.123, y: 25 }, beside[1]], { x: 100, y: 75 }, 6, (value) => value), { x: 100.06, y: 74.94 });
});

test('the corners of a drawn route come back, rounded or not', () => {
    assert.deepEqual(cornersOf('M0,0L20,0L20,50'), routeOf([0, 0], [20, 0], [20, 50]));
    assert.deepEqual(cornersOf('M0,0L10,0Q20,0 20,10L20,40Q20,50 30,50L60,50'), routeOf([0, 0], [20, 0], [20, 50], [60, 50]));
    assert.deepEqual(cornersOf(null), []);
});

test('a handle sits at the free place nearest to the middle of its segment', () => {
    const place = (zones, margin = 15) => handlePlace({ x: 0, y: 10 }, { x: 100, y: 10 }, margin, zones);
    const zone = (left, right) => ({ left, top: 0, right, bottom: 20 });
    assert.deepEqual(place([]), { x: 50, y: 10 });
    assert.deepEqual(place([zone(40, 70)]), { x: 40, y: 10 });
    assert.deepEqual(place([zone(20, 60)]), { x: 60, y: 10 });
    assert.deepEqual(place([zone(40, 70), zone(30, 45)]), { x: 70, y: 10 });
    assert.deepEqual(place([{ left: 0, top: 30, right: 100, bottom: 50 }]), { x: 50, y: 10 });
    assert.equal(place([zone(10, 90)]), null);
    assert.equal(place([], 51), null);
    assert.deepEqual(handlePlace({ x: 10, y: 20 }, { x: 70, y: 100 }, 50, []), { x: 40, y: 60 });
    assert.deepEqual(handlePlace({ x: 10, y: 20 }, { x: 70, y: 100 }, 15, [{ left: 0, top: 40, right: 100, bottom: 68 }]), { x: 46, y: 68 });
});

test('a resize handle moves along its side away from a port', () => {
    const port = (side, ratio) => ({ id: `${side}${ratio}`, side, ratio, offset: 0 });
    const places = (ports, zoom = 1, badges = [], w = 100, h = 50) => Object.fromEntries(resizePlaces({ id: 'a', x: 10, y: 20, w, h, ports }, zoom, badges).map(({ handle, x, y }) => [handle, [x, y]]));
    const plain = { nw: [10, 20], n: [60, 20], ne: [110, 20], e: [110, 45], se: [110, 70], s: [60, 70], sw: [10, 70], w: [10, 45] };
    assert.deepEqual(places([]), plain);
    assert.deepEqual(places(undefined), plain);
    assert.deepEqual(places([port('top', 0.2), port('right', 0.1), port('left', 0.9)]), plain);
    assert.deepEqual(places([port('top', 0.5), port('right', 0.5)]), { ...plain, n: [50, 20], e: [110, 35] });
    assert.deepEqual(places([port('top', 0.5), port('top', 0.4)]), { ...plain, n: [70, 20] });
    assert.deepEqual(places([port('top', 0.5)], 2), { ...plain, n: [53, 20] });
    const { e, ...rest } = plain;
    assert.deepEqual(places([port('right', 0.5)], 1, [], 100, 50 - 20), { ...rest, se: [110, 50], s: [60, 50], sw: [10, 50], w: [10, 35] });
});

test('a corner under a badge that can be clicked has no resize handle', () => {
    const handles = (badge, zoom = 1) => resizePlaces({ id: 'a', x: 0, y: 0, w: 100, h: 50 }, zoom, [badge]).map(({ handle, x }) => `${handle}${x}`);
    assert.deepEqual(handles({ left: 92, top: -8, right: 108, bottom: 8 }), ['nw0', 'n50', 'e100', 'se100', 's50', 'sw0', 'w0']);
    assert.deepEqual(handles({ left: 105, top: -8, right: 121, bottom: 8 }), ['nw0', 'n50', 'ne100', 'e100', 'se100', 's50', 'sw0', 'w0']);
    assert.deepEqual(handles({ left: 105, top: -8, right: 121, bottom: 8 }, 0.5), ['nw0', 'n50', 'e100', 'se100', 's50', 'sw0', 'w0']);
    assert.deepEqual(handles({ left: 40, top: -8, right: 108, bottom: 8 }), ['nw0', 'n34', 'e100', 'se100', 's50', 'sw0', 'w0']);
});

test('links end on the outline of ellipses and diamonds', () => {
    const shaped = (outline, x, y) => ({ ...box('b', x, y), outline });
    const link = (form) => ({ stub: 20, form });
    assert.equal(toPath(routeLink(link('orthogonal'), box('a', 0, 0), shaped('diamond', 300, 20))), 'M100,35L320,35');
    assert.equal(toPath(routeLink(link('orthogonal'), box('a', 0, 0), shaped('ellipse', 300, 20))), 'M100,35L304.17,35');
    assert.equal(toPath(routeLink(link('straight'), box('a', 0, 0), shaped('diamond', 300, 150))), 'M100,50L325,162.5');
    assert.equal(toPath(routeLink(link('straight'), box('a', 0, 0), shaped('ellipse', 300, 150))), 'M100,50L314.64,157.32');
});

test('links end on the edges of a path', () => {
    const triangle = [0.5, 0, 1, 1, 1, 1, 0, 1, 0, 1, 0.5, 0];
    const bracket = [0.3, 0, 0, 0, 0, 0, 0, 1, 0, 1, 0.3, 1, 0.3, 1, 0.3, 0];
    const shaped = (x, y, edges, outline = 'path') => ({ ...box('b', x, y), outline, edges });
    const link = (form) => ({ source: 'a', target: 'b', form, stub: 20 });
    const route = (target, form = 'orthogonal', flow = null) => toPath(routeLink(link(form), box('a', 0, 0), target, 0, flow));
    assert.equal(route(shaped(300, 0, triangle)), 'M100,25L325,25');
    assert.equal(route(shaped(300, 20, triangle)), 'M100,35L335,35');
    assert.equal(route(shaped(60, 200, triangle)), 'M80,50L80,230');
    assert.equal(route(shaped(300, 200, triangle), 'orthogonal', 'right'), 'M100,25L200,25L200,225L325,225');
    assert.equal(route(shaped(300, 0, triangle), 'straight'), 'M100,25L325,25');
    assert.equal(route(shaped(-300, 0, bracket)), 'M0,25L-200,25');
    assert.equal(route(shaped(-300, 0, bracket), 'straight'), 'M0,25L-200,25');
    assert.equal(route(shaped(300, 0, undefined)), 'M100,25L300,25');
    assert.equal(route(shaped(300, 0, triangle, null)), 'M100,25L300,25');
});

test('a link of an arranged tree joins the sides of its flow and a port still wins', () => {
    const link = (targetPort) => ({ source: 'a', target: 'b', targetPort, stub: 20, form: 'straight' });
    const far = box('b', 160, -300);
    assert.equal(toPath(routeLink(link(), box('a', 0, 0), box('b', 160, -320))), 'M62.5,0L197.5,-270');
    assert.equal(toPath(routeLink(link(), box('a', 0, 0), far, 0, 'right')), 'M100,25L160,-275');
    assert.equal(toPath(routeLink(link(), box('a', 0, 0), far, 0, 'left')), 'M0,25L260,-275');
    assert.equal(toPath(routeLink(link(), box('a', 0, 0), far, 0, 'down')), 'M50,50L210,-300');
    assert.equal(toPath(routeLink(link(), box('a', 0, 0), box('b', 300, 0), 0, 'up')), 'M50,0L350,50');
    assert.equal(toPath(routeLink(link(), box('a', 0, 0), far, 0, 'mindmap')), 'M100,25L160,-275');
    assert.equal(toPath(routeLink(link(), box('a', 0, 0), box('b', -300, 0), 0, 'mindmap')), 'M0,25L-200,25');
    assert.equal(toPath(routeLink(link('in'), box('a', 0, 0), service('b', -300, -300), 0, 'mindmap')), 'M0,25L-300,-275');
});

test('the tree parent is the first tree link that ends at a node and the root is the last parent before a repeat', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [box('r', 0, 0), box('a', 200, 0), box('b', 400, 0), box('x', 0, 200), { ...box('g', 600, 0), attachment: { side: 'top', ratio: 0.5 } }, box('p', 0, 400), box('q', 200, 400)],
        links: [
            { id: 'ra', source: 'r', target: 'a', tree: true },
            { id: 'xa', source: 'x', target: 'a', tree: true },
            { id: 'ab', source: 'a', target: 'b', tree: true },
            { id: 'xr', source: 'x', target: 'r' },
            { id: 'bg', source: 'b', target: 'g', tree: true },
            { id: 'pq', source: 'p', target: 'q', tree: true },
            { id: 'qp', source: 'q', target: 'p', tree: true },
        ],
    });
    assert.equal(table.treeParent('a').id, 'ra');
    assert.equal(table.treeParent('b').id, 'ab');
    assert.equal(table.treeParent('r'), null);
    assert.equal(table.treeParent('g'), null);
    assert.equal(table.treeRoot('b'), 'r');
    assert.equal(table.treeRoot('r'), 'r');
    assert.equal(table.treeRoot('p'), 'q');
});

test('the size of content fits the cells of its labels, its padding and its minimum', () => {
    const label = (row, column, width, height) => ({ row, column, width, height });
    assert.deepEqual(contentSize([label('middle', 'middle', 50, 20)], 6, 0, 0), { width: 62, height: 32 });
    assert.deepEqual(contentSize([label('middle', 'middle', 50, 20), label('middle', 'middle', 30, 20)], 6, 0, 0), { width: 62, height: 52 });
    assert.deepEqual(contentSize([
        label('top', 'start', 30, 10),
        label('top', 'end', 20, 10),
        label('middle', 'start', 10, 20),
        label('middle', 'middle', 40, 20),
        label('middle', 'end', 20, 20),
    ], 6, 0, 0), { width: 92, height: 52 });
    assert.deepEqual(contentSize([label('middle', 'middle', 10, 10)], 6, 40, 30), { width: 40, height: 30 });
    assert.deepEqual(contentSize([label('middle', 'middle', 50.2, 20.1)], 6, 0, 0), { width: 63, height: 33 });
    assert.deepEqual(contentSize([], 6, 0, 0), { width: 12, height: 12 });
});

test('measured sizes are sent in messages that stay below the size limit of a connection', () => {
    const size = (id, slot) => ({ id, slot, width: 100, height: 20 });
    assert.deepEqual(fitMessages([]), []);
    assert.deepEqual(fitMessages([size('a', null), size('b', 'label')]), [{ ids: ['a', 'b'], slots: [null, 'label'], widths: [100, 100], heights: [20, 20] }]);
    const long = '\u540d'.repeat(30);
    for (const many of [(i) => size(`${long}${i}`, 'label'), (i) => size(String(i), long), (i) => ({ id: String(i), slot: null, width: 1234.5678, height: 1234.5678 })]) {
        const sizes = Array.from({ length: 2000 }, (_, i) => many(i));
        const messages = fitMessages(sizes);
        assert.deepEqual(messages.flatMap((message) => message.ids), sizes.map((item) => item.id));
        assert.ok(messages.every((message) => new TextEncoder().encode(JSON.stringify(Object.values(message))).length < 30000));
    }
    assert.equal(fitMessages([size('x'.repeat(50000), 'label'), size('b', 'label')]).length, 2);
});

test('pan bounds keep the visible area inside them and center bounds that are smaller', () => {
    const bounds = { x: 100, y: 50, width: 1000, height: 500 };
    const inside = { zoom: 1, x: -300, y: -150 };
    assert.deepEqual(limitView({ zoom: 1, x: 0, y: -100 }, 400, 300, bounds), { zoom: 1, x: -100, y: -100 });
    assert.deepEqual(limitView({ zoom: 1, x: -900, y: -400 }, 400, 300, bounds), { zoom: 1, x: -700, y: -250 });
    assert.deepEqual(limitView({ zoom: 0.25, x: 10, y: 10 }, 400, 300, bounds), { zoom: 0.25, x: 50, y: 75 });
    assert.equal(limitView(inside, 400, 300, bounds), inside);
    assert.equal(limitView(inside, 400, 300, null), inside);
});

test('a corner radius rounds each bend with a curve no longer than half of either side', () => {
    const points = [{ x: 0, y: 0 }, { x: 100, y: 0 }, { x: 100, y: 50 }, { x: 160, y: 50 }];
    assert.equal(toPath(points, 'orthogonal', 0, 0, 10), 'M0,0L90,0Q100,0 100,10L100,40Q100,50 110,50L160,50');
    assert.equal(toPath(points, 'orthogonal', 0, 0, 1000), 'M0,0L75,0Q100,0 100,25L100,25Q100,50 125,50L160,50');
    assert.equal(toPath(points, 'orthogonal', 0, 20, 1000), 'M0,0L75,0Q100,0 100,25L100,30Q100,50 120,50L140,50');
    assert.equal(toPath(points, 'orthogonal'), 'M0,0L100,0L100,50L160,50');
    assert.equal(toPath(points, 'orthogonal', 0, 0, Number.NaN), 'M0,0L100,0L100,50L160,50');
    assert.equal(toPath(points, 'curved', 0, 0, 10), 'M0,0C100,0 100,50 160,50');
});

test('a curve reaches out at most the range of boxes from its ends', () => {
    const link = { source: 'a', target: 'b', sourcePort: 'out', targetPort: 'out', stub: 20, form: 'curved' };
    const points = routeLink(link, service('a', 1e12 - 100, 0), service('b', -1e12, 1e12 - 50));
    assert.deepEqual(points.map((point) => [point.x, point.y]), [[1e12, 25], [2e12, 25], [100, 1e12 - 25], [-1e12 + 100, 1e12 - 25]]);
});

test('a curve from ports that stand out stays inside the route range', () => {
    const link = { source: 'a', target: 'b', sourcePort: 'out', targetPort: 'out', stub: 20, form: 'curved' };
    const outward = (id, x, y) => box(id, x, y, [
        { id: 'in', side: 'left', ratio: 0.5, offset: 10 },
        { id: 'out', side: 'right', ratio: 0.5, offset: 10 },
    ]);
    const upright = (id, x, y) => box(id, x, y, [
        { id: 'in', side: 'top', ratio: 0.5, offset: 10 },
        { id: 'out', side: 'bottom', ratio: 0.5, offset: 10 },
    ]);
    const points = routeLink(link, outward('a', 1e12 - 100, 0), outward('b', -1e12, 1e12 - 50));
    assert.deepEqual(points.map((point) => [point.x, point.y]), [[1e12 + 10, 25], [2e12, 25], [110, 1e12 - 25], [-1e12 + 110, 1e12 - 25]]);
    const vertical = routeLink(link, upright('a', 0, 1e12 - 50), upright('b', 1e12 - 100, -1e12));
    assert.deepEqual(vertical.map((point) => [point.x, point.y]), [[50, 1e12 + 10], [50, 2e12], [1e12 - 50, 60], [1e12 - 50, -1e12 + 60]]);
});

test('bends go to the grid line nearest the middle between the stubs', () => {
    assert.equal(gridMiddle(120, 383, 10), 250);
    assert.equal(gridMiddle(383, 120, 10), 250);
    assert.equal(gridMiddle(121, 125, 10), 123);
    assert.equal(gridMiddle(120, 383, 0), 251.5);
    assert.equal(gridMiddle(-35, -5, 10), -20);
});

test('a line between ports of the same side turns beyond both elements', () => {
    const route = (port, x, y) => toPath(routeLink({ source: 'a', target: 'b', sourcePort: port, targetPort: port, stub: 20, form: 'orthogonal' }, service('a', 0, 0), service('b', x, y), 10));
    assert.equal(route('out', 40, 200), 'M100,25L160,25L160,225L140,225');
    assert.equal(route('out', -53, 200), 'M100,25L120,25L120,225L47,225');
    assert.equal(route('in', -47, 200), 'M0,25L-70,25L-70,225L-47,225');
    assert.equal(route('in', 40, 200), 'M0,25L-20,25L-20,225L40,225');
    assert.equal(route('top', 200, -40), 'M25,0L25,-60L225,-60L225,-40');
    assert.equal(route('top', 200, 40), 'M25,0L25,-20L225,-20L225,40');
});

test('the first turn of a line lies on the grid when there is room', () => {
    const ports = (id, x, y, w) => ({ id, x, y, w, h: 50, ports: [['in', 'left'], ['out', 'right'], ['top', 'top']].map(([port, side]) => ({ id: port, side, ratio: 0.5, offset: 0 })) });
    const route = (from, to, target, grid) => toPath(routeLink({ sourcePort: from, targetPort: to, stub: 20, form: 'orthogonal' }, ports('a', 0, 0, 103), target, grid));
    assert.equal(route('out', 'out', ports('b', -50, 200, 100), 10), 'M103,25L130,25L130,225L50,225');
    assert.equal(route('out', 'out', ports('b', -50, 200, 100), 0), 'M103,25L123,25L123,225L50,225');
    assert.equal(route('out', 'in', ports('b', 146, 200, 100), 10), 'M103,25L124.5,25L124.5,225L146,225');
    assert.equal(route('out', 'top', ports('b', 77, 200, 100), 10), 'M103,25L127,25L127,200');
});

test('a curve that has to turn back goes around with rounded corners', () => {
    const route = (target, link = {}, grid = 10) => routeLink({ sourcePort: 'out', targetPort: 'in', stub: 20, form: 'curved', ...link }, service('a', 0, 0), target, grid);
    const path = (...args) => toPath(route(...args), 'orthogonal');
    assert.equal(path(service('b', -300, 200)), 'M100,25L120,25L120,130L-320,130L-320,225L-300,225');
    assert.equal(path(service('b', -300, 20)), 'M100,25L120,25L120,90L-320,90L-320,45L-300,45');
    assert.equal(path(service('b', -300, 60)), 'M100,25L120,25L120,130L-320,130L-320,85L-300,85');
    assert.equal(route(service('b', -300, -200), { sourcePort: 'in', targetPort: 'out' }).length, 4);
    assert.equal(route(service('b', 300, 200)).length, 4);
    assert.equal(route(service('b', 300, 200), { targetPort: 'out' }).length, 4);
    assert.equal(toPath(route(service('b', -300, 200)), 'curved', 0, 0, 10).startsWith('M100,25L110,25Q120,25 120,35'), true);
});

test('a line through a narrow gap turns between the elements', () => {
    const route = (x) => toPath(routeLink({ source: 'a', target: 'b', sourcePort: 'out', targetPort: 'in', stub: 20, form: 'orthogonal' }, service('a', 0, 0), service('b', x, 200), 10));
    assert.equal(route(107), 'M100,25L103.5,25L103.5,225L107,225');
    assert.equal(route(110), 'M100,25L105,25L105,225L110,225');
    assert.equal(route(120), 'M100,25L110,25L110,225L120,225');
});

test('a link takes the nearest ports of the same set while an element moves', () => {
    const sides = [['left', 'left'], ['right', 'right']].map(([id, side]) => ({ id, side, ratio: 0.5, offset: 0, group: 'row' }));
    const table = new DiagramTable({
        version: 1,
        boxes: [box('a', 0, 0, sides), box('b', 500, 0, sides), box('c', 0, 400, sides), box('d', 9, 30), box('band', -400, 0)].map((x) => ({ ...x, registered: true, whole: true, connectable: true })),
        links: [{ id: 'ab', source: 'a', target: 'b', sourcePort: 'right', targetPort: 'left' }, { id: 'aa', type: 'self', source: 'a', target: 'a', sourcePort: 'left', targetPort: 'right' }, { id: 'ac', source: 'a', target: 'c', sourcePort: 'right', targetPort: 'right' }, { id: 'ad', source: 'a', target: 'd', sourcePort: 'right' }],
    });
    const schema = { types: new Map(), linkTypes: new Map([['self', { allowSelf: true, allowCrossParent: true, allowCycles: true }]]) };
    const nearest = (id, source, target) => {
        const link = table.links.get(id);
        const ports = nearestPorts(table, schema, link, { ...table.boxes.get(link.source), ...source }, { ...table.boxes.get(link.target), ...target });
        return ports && [ports.sourcePort, ports.targetPort];
    };
    assert.equal(nearest('ab', {}, { x: 300 }), null);
    assert.deepEqual(nearest('ab', {}, { x: -500 }), ['left', 'right']);
    assert.equal(nearest('ab', { x: 900 }, { x: 1400 }), null);
    assert.deepEqual(nearest('ab', { w: 1200 }, {}), ['left', 'left']);
    assert.deepEqual(nearest('ac', {}, { w: 1200 }), ['left', 'left']);
    assert.equal(nearest('ad', { x: 0.4 }, { x: 0.4 }), null);
    assert.equal(nearest('ab', { ...table.boxes.get('band') }, { x: -900 }), null);
    assert.equal(nearest('aa', { h: 90 }, { h: 90 }), null);
});

test('the ends of a link are drawn at the outermost groups without the other end', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [
            { ...box('outer', 0, 0), kind: 'group' }, { ...box('inner', 0, 0), kind: 'group', parent: 'outer' }, { ...box('beside', 0, 0), kind: 'group', parent: 'outer' }, { ...box('other', 0, 0), kind: 'group' },
            { ...box('a', 0, 0), parent: 'inner' }, { ...box('b', 0, 0), parent: 'beside' }, { ...box('c', 0, 0), parent: 'other' }, box('free', 0, 0), { ...box('gate', 0, 0), parent: 'outer', attachment: { side: 'top', ratio: 0.5 } },
            { ...box('deep', 0, 0), parent: 'inner', attachment: { side: 'top', ratio: 0.5 } },
        ],
        links: [{ id: 'ac', source: 'a', target: 'c', sourceGroup: 'outer', targetGroup: 'other', stub: 20, form: 'orthogonal' }],
    });
    const ends = (source, target) => {
        const { sourceGroup, targetGroup } = groupEnds(table, source, target);
        return [sourceGroup, targetGroup];
    };
    assert.deepEqual(ends('a', 'c'), ['outer', 'other']);
    assert.deepEqual(ends('a', 'b'), ['inner', 'beside']);
    assert.deepEqual(ends('a', 'free'), ['outer', undefined]);
    assert.deepEqual(ends('a', 'outer'), ['inner', undefined]);
    assert.deepEqual(ends('a', 'a'), [undefined, undefined]);
    assert.deepEqual(ends('gate', 'c'), [undefined, 'other']);
    assert.deepEqual(ends('deep', 'c'), ['outer', 'other']);
    assert.deepEqual(ends('deep', 'b'), [undefined, 'beside']);
    assert.deepEqual([...table.linksOf(['outer'])].map((link) => link.id), ['ac']);
    assert.deepEqual([...table.linksOf(['a'])].map((link) => link.id), ['ac']);
});

test('the table knows descendants, moving sets and links', () => {
    const table = new DiagramTable({
        version: 3,
        boxes: [
            { ...box('vpc', 0, 0), kind: 'group' },
            { ...box('subnet', 10, 10), kind: 'group', parent: 'vpc' },
            { ...box('a', 20, 20), parent: 'subnet' },
            box('b', 500, 0),
            { ...box('asg', 0, 0), kind: 'overlay', members: ['b'] },
        ],
        links: [{ id: 'ab', source: 'a', target: 'b', stub: 20, form: 'orthogonal' }],
    });
    assert.deepEqual(table.descendants('vpc').sort(), ['a', 'subnet']);
    assert.deepEqual(table.ancestors('a'), ['subnet', 'vpc']);
    assert.equal(table.depth('a', new Map()), 2);
    assert.deepEqual(table.outermost(['a', 'subnet', 'b'], new Set(['subnet'])), ['subnet', 'b']);
    assert.deepEqual([...table.ancestorsOf(['a', 'subnet'])].sort(), ['subnet', 'vpc']);
    assert.deepEqual([...table.movingSet(['subnet'])].sort(), ['a', 'subnet']);
    assert.deepEqual([...table.movingSet(['asg'])], ['b', 'asg']);
    assert.deepEqual([...table.movingSet(['a'])], ['a']);
    assert.deepEqual([...table.movingSet(['b'])], ['b', 'asg']);
    table.boxes.get('asg').hiddenFrames = ['hidden'];
    table.carried.set('asg', ['hidden']);
    assert.deepEqual([...table.movingSet(['b'])], ['b']);
    assert.deepEqual([...table.movingSet(['asg'])], ['b', 'asg']);
    assert.deepEqual([...table.linksOf(['a'])].map((l) => l.id), ['ab']);
    const below = [{ side: 'bottom', from: -10, to: 90, far: 23 }];
    table.apply({ version: 4, boxes: [box('c', 0, 0)], labels: [{ id: 'a', labels: below }], links: [], removed: ['ab'] });
    assert.equal(table.version, 4);
    assert.equal(table.linksOf(['a']).size, 0);
    assert.ok(table.boxes.has('c'));
    assert.deepEqual(table.boxes.get('a'), { ...box('a', 20, 20), parent: 'subnet', labels: below });
    table.apply({ version: 5, boxes: [], labels: [{ id: 'a' }], links: [], removed: [] });
    assert.equal(table.boxes.get('a').labels, undefined);
    assert.equal(table.root, null);
    for (const [root, expected] of [[{ id: 'vpc', w: 300 }, 300], [undefined, 300], [{ id: 'vpc', w: 400 }, 400]]) {
        table.apply({ version: 6, boxes: [], labels: [], links: [], removed: [], root });
        assert.equal(table.root.w, expected);
    }
});

test('what is hidden counts for the limits', () => {
    const schema = {
        types: new Map([['area', { name: 'area', maxChildren: 4 }], ['few', { name: 'few', max: 3 }]]),
        linkTypes: new Map([['arrow', { name: 'arrow', allowSelf: true, allowDuplicate: true, allowCrossParent: true, allowCycles: true }]]),
    };
    const plug = (id, x, more) => ({ ...box(id, x, 400, [{ id: 'in', side: 'left', ratio: 0.5, offset: 0, max: 2 }]), registered: true, connectable: true, whole: true, ...more });
    const table = new DiagramTable({
        version: 1,
        boxes: [
            { ...box('g', 0, 0), kind: 'group', type: 'area', w: 400, h: 300, hiddenChildren: 2, hiddenBounds: [20, 20, 300, 170] },
            { ...box('c', 40, 200), parent: 'g' },
            { ...box('few', 600, 0), type: 'few', registered: true },
            plug('p', 600),
            plug('q', 900, { hiddenLinks: { in: 1 } }),
        ],
        links: [{ id: 'pq', source: 'p', target: 'q', targetPort: 'in' }],
        hiddenCounts: { few: 1 },
    });
    const countOf = (name) => table.countOfType(name);
    assert.ok(canHold(schema, table, table.boxes.get('g'), 1));
    assert.ok(!canHold(schema, table, table.boxes.get('g'), 2));
    assert.ok(!isFull(schema, { name: 'few' }, countOf));
    assert.ok(isFull(schema, { item: { counts: { few: 2 } } }, countOf));
    assert.equal(checkConnection(table, schema, { element: 'p' }, { element: 'q', port: 'in' }, 'arrow'), 'limit');
    assert.equal(checkConnection(table, schema, { element: 'p' }, { element: 'q', port: 'in' }, 'arrow', 'pq'), null);
    assert.deepEqual(table.innerBounds('g', [10, 10, 10, 10]), { left: 10, top: 10, right: 310, bottom: 260 });
    table.boxes.delete('c');
    table.index();
    assert.deepEqual(table.innerBounds('g', [10, 10, 10, 10]), { left: 10, top: 10, right: 310, bottom: 180 });
    table.set({ version: 2, boxes: [], links: [] });
    assert.equal(table.countOfType('few'), 0);
});

test('what is hidden moves with its group before the answer', async () => {
    const hidden = [620, 20, 900, 170];
    const start = () => {
        const table = new DiagramTable({
            version: 1,
            boxes: [
                { ...box('g', 600, 0), kind: 'group', type: 'area', w: 400, h: 300, resizable: true, hiddenBounds: hidden },
                { ...box('inner', 620, 180), kind: 'group', type: 'area', parent: 'g', hiddenBounds: [630, 190, 680, 220] },
                { ...box('other', 0, 600), kind: 'group', type: 'area', hiddenBounds: [10, 610, 60, 640] },
            ],
            links: [],
        });
        const controller = Object.create(DiagramController.prototype);
        const clear = { replaceChildren() { } };
        Object.assign(controller, {
            table, schema: { types: new Map([['area', { name: 'area', padding: [10, 10, 10, 10] }]]) }, options: { resizeEnabled: true, optimistic: true }, layers: { guides: clear, preview: clear }, view: { x: 0, y: 0, zoom: 1 },
            root: { dataset: { version: '1' } }, pending: [], commits: Promise.resolve(), selectionNumber: 0, sink: { value: '' },
            dotnet: { invokeMethodAsync: () => Promise.resolve({ accepted: false }) }, answered: (call) => call, snapLines: () => ({ x: [], y: [] }), beginDrag(drag) { this.drag = drag; },
        });
        for (const name of ['markSplit', 'drawSelection', 'syncSink', 'track', 'takeMoved', 'placeEditor', 'rebaseDrag', 'refreshDrag', 'flushTyped', 'selectionArgument']) {
            controller[name] = () => { };
        }
        return controller;
    };
    const move = { roots: ['g'], moving: new Set(['g', 'inner']), links: new Set(), dx: -500, dy: 40, elements: new Map(), badgeSets: new Map(), paths: new Map(), saved: new Map(), written: new Map() };
    const boundsOf = (controller) => ['g', 'inner', 'other'].map((id) => controller.table.boxes.get(id).hiddenBounds);
    for (const finish of [
        (controller) => controller.finishMove({ ...move }),
        (controller) => {
            controller.nudge = { ...move, timer: 0, watcher: { disconnect() { } }, bounds: { x: 600, y: 0, w: 400, h: 300 } };
            controller.flushNudge();
        },
    ]) {
        const controller = start();
        finish(controller);
        assert.deepEqual(boundsOf(controller), [[120, 60, 400, 210], [130, 230, 180, 260], [10, 610, 60, 640]]);
        const g = controller.table.boxes.get('g');
        controller.startResize({ hit: { id: 'g', handle: 'e' }, world: { x: 0, y: 0 } });
        assert.deepEqual(limitResize({ left: g.x, top: g.y, right: g.x + g.w + 20, bottom: g.y + g.h }, 'e', controller.drag.limits), { x: 100, y: 40, w: 420, h: 300 });
        controller.drag = null;
        await controller.commits;
        assert.deepEqual(boundsOf(controller), [hidden, [630, 190, 680, 220], [10, 610, 60, 640]]);
    }
});

test('nothing is dragged in while an element is picked', () => {
    const entered = (picking) => {
        const controller = Object.create(DiagramController.prototype);
        Object.assign(controller, {
            options: { dropEnabled: true, picking }, schema: { types: new Map([['box', { name: 'box', w: 100, h: 50 }]]) }, table: { version: 1 }, root: { classList: { add() { } } },
            finishEdit() { }, closePicker() { }, endLinking() { }, hideReason() { }, watchDrawn() { }, placeSelectionBar() { },
        });
        return [controller.enterExternal({ typeName: 'box' }), Boolean(controller.external)];
    };
    assert.deepEqual(entered(null), [true, true]);
    assert.deepEqual(entered(3), [false, false]);
});

test('a drag from outside is let go when an element is to be picked', () => {
    const lost = [];
    const controller = Object.create(DiagramController.prototype);
    Object.assign(controller, { options: {}, labels: { tooltips: true }, view: { x: 0, y: 0, zoom: 1 }, toolNumber: 0 });
    for (const name of ['finishEdit', 'closePicker', 'connectBar', 'syncSink', 'applyDetail', 'clearHover', 'endLinking', 'applyTool', 'refreshDrag', 'applyOptionClasses', 'syncScrollBars', 'updateGrid', 'updatePages', 'drawSelection', 'leaveExternal']) {
        controller[name] = () => { };
    }
    controller.external = { carry: { source: { lost: (view) => lost.push(view) } } };
    const options = { minZoom: 0.05, maxZoom: 8, toolNumber: 0 };
    controller.setOptions(options);
    assert.equal(lost.length, 0);
    controller.setOptions({ ...options, picking: 1 });
    assert.deepEqual(lost, [controller]);
    controller.setOptions({ ...options, picking: 1 });
    assert.equal(lost.length, 1);
});

test('the moving set follows tree links forward once each and not through nodes on a frame', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [
            { ...box('area', 600, 0), kind: 'group' },
            box('a', 0, 0),
            box('b', 200, 0),
            box('c', 400, 0),
            box('d', 0, 300),
            { ...box('in', 640, 40), parent: 'area' },
            { ...box('gw', 0, 0), parent: 'area', attachment: { side: 'top', ratio: 0.5 } },
            box('e', 0, 600),
        ],
        links: [
            { id: 'ab', source: 'a', target: 'b', tree: true },
            { id: 'bc', source: 'b', target: 'c', tree: true },
            { id: 'ca', source: 'c', target: 'a', tree: true },
            { id: 'barea', source: 'b', target: 'area', tree: true },
            { id: 'ad', source: 'a', target: 'd' },
            { id: 'egw', source: 'e', target: 'gw', tree: true },
            { id: 'gwd', source: 'gw', target: 'd', tree: true },
        ],
    });
    assert.deepEqual([...table.movingSet(['a'])].sort(), ['a', 'area', 'b', 'c', 'gw', 'in']);
    assert.deepEqual([...table.movingSet(['c'])].sort(), ['a', 'area', 'b', 'c', 'gw', 'in']);
    assert.deepEqual([...table.movingSet(['d'])], ['d']);
    assert.deepEqual([...table.movingSet(['e'])], ['e']);
    assert.deepEqual([...table.movingSet(['gw'])], ['gw']);
});

test('deep trees are walked once per call', { timeout: 10000 }, () => {
    const count = 50000;
    const boxes = Array.from({ length: count }, (_, i) => ({ ...box(`g${i}`, 0, 0), kind: 'group', ...(i > 0 ? { parent: `g${i - 1}` } : {}) }));
    const table = new DiagramTable({ version: 1, boxes, links: [] });
    const ids = boxes.map((b) => b.id).reverse();
    const depths = new Map();
    assert.equal(ids.reduce((max, id) => Math.max(max, table.depth(id, depths)), 0), count - 1);
    assert.deepEqual(table.outermost(ids, new Set(ids)), ['g0']);
    assert.equal(table.ancestorsOf(ids).size, count - 1);
});

test('links are framed by their ends and overlay groups by their members', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [box('a', 0, 0), box('b', 500, 100), { ...box('asg', 0, 0), kind: 'overlay', members: ['b'] }],
        links: [{ id: 'ab', source: 'a', target: 'b' }, { id: 'ag', source: 'a', target: 'asg' }],
    });
    assert.deepEqual(elementBounds(table, ['ab']), { x: 0, y: 0, width: 600, height: 150 });
    assert.deepEqual(elementBounds(table, ['ag']), { x: 0, y: 0, width: 600, height: 150 });
    assert.deepEqual(elementBounds(table, ['asg']), { x: 500, y: 100, width: 100, height: 50 });
    table.links.set('ab', { ...table.links.get('ab'), route: [100, 25, 200, 25, 200, 400, 550, 400, 550, 150] });
    assert.deepEqual(elementBounds(table, ['ab']), { x: 0, y: 0, width: 600, height: 400 });
    assert.equal(elementBounds(table, ['missing']), null);
});

test('a link to an element hidden in a collapsed group joins the header and not a port', () => {
    const header = { id: 'g', kind: 'group', x: 0, y: 0, w: 400, h: 40, folded: true, ports: [{ id: 'out', side: 'right', ratio: 0.25, offset: 0 }] };
    const link = { source: 'n', sourcePort: 'out', sourceBand: 'g', target: 'b', stub: 20, form: 'orthogonal' };
    const back = { source: 'b', target: 'n', targetPort: 'out', targetBand: 'g', stub: 20, form: 'orthogonal' };
    assert.equal(toPath(routeLink(link, header, box('b', 600, 0))), 'M400,20L600,20');
    assert.equal(toPath(routeLink(back, box('b', 600, 0), header)), 'M600,20L400,20');
    assert.equal(toPath(routeLink({ ...link, source: 'g', sourceBand: undefined }, header, box('b', 600, 0))), 'M400,10L600,10');
});

test('the table knows the header that hides the ends of links and the members of overlays', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [
            { ...box('g', 0, 0), kind: 'group', w: 400, h: 40, folded: true, selectable: true },
            { ...box('b', 600, 0), selectable: true },
            { ...box('c', 600, 300), selectable: true },
            { ...box('d', 900, 300), selectable: true },
            { ...box('both', 0, 0), kind: 'overlay', members: ['b'], bands: ['g'] },
            { ...box('inside', 0, 0), kind: 'overlay', members: [], bands: ['g'] },
            { ...box('empty', 0, 0), kind: 'overlay', members: [] },
        ],
        links: [
            { id: 'nb', source: 'n', sourceBand: 'g', target: 'b', tree: true, selectable: true },
            { id: 'cm', source: 'c', target: 'm', targetBand: 'g', tree: true, selectable: true },
            { id: 'md', source: 'm', sourceBand: 'g', target: 'd' },
        ],
        carried: { g: ['n'], n: ['b'] },
    });
    assert.deepEqual(elementBounds(table, ['nb']), { x: 0, y: 0, width: 700, height: 50 });
    assert.deepEqual(elementBounds(table, ['both']), { x: 0, y: 0, width: 700, height: 50 });
    assert.deepEqual(elementBounds(table, ['inside']), { x: 0, y: 0, width: 400, height: 40 });
    assert.deepEqual([...table.movingSet(['g'])].sort(), ['b', 'both', 'g', 'inside']);
    assert.deepEqual([...table.movingSet(['b'])], ['b']);
    assert.deepEqual([...table.movingSet(['c'])], ['c']);
    assert.deepEqual([...table.linksOf(['g'])].map((l) => l.id), ['nb', 'cm', 'md']);
    assert.deepEqual([...table.linksOf(['m'])].map((l) => l.id), ['cm', 'md']);
    assert.deepEqual(table.linkMiddle(table.links.get('nb')), { x: 425, y: 22.5 });
    assert.equal(table.parentOf('b'), null);
    assert.equal(table.treeParent('b'), null);
    assert.deepEqual(table.treeChildren('g'), []);
    assert.equal(table.neighborOf(['g'], null, 'right'), 'b');
    assert.equal(table.neighborOf(['b'], null, 'left'), 'g');
    assert.equal(table.neighborOf(['nb'], null, 'left'), 'g');
    assert.deepEqual(table.tabOrder(null), ['g', 'nb', 'b', 'cm', 'c', 'd']);
});

test('the moving set goes on through a hidden element to the nodes that its tree links end at', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [{ ...box('g', 0, 0), kind: 'group', folded: true }, { ...box('h', 0, 300), kind: 'group', folded: true }, box('a', 600, 0), box('b', 900, 0), box('c', 1200, 0)],
        links: [
            { id: 'am', source: 'a', target: 'm', targetBand: 'g', tree: true },
            { id: 'mb', source: 'm', sourceBand: 'g', target: 'b', tree: true },
            { id: 'bc', source: 'b', target: 'c', tree: true },
            { id: 'mp', source: 'm', sourceBand: 'g', target: 'p', targetBand: 'h', tree: true },
            { id: 'pm', source: 'p', sourceBand: 'h', target: 'm', targetBand: 'g', tree: true },
        ],
        carried: { a: ['m'], g: ['m'], m: ['b', 'p'], h: ['p'], p: ['m'] },
    });
    assert.deepEqual([...table.movingSet(['a'])].sort(), ['a', 'b', 'c']);
    assert.deepEqual([...table.movingSet(['g'])].sort(), ['b', 'c', 'g']);
    assert.deepEqual([...table.movingSet(['h'])].sort(), ['b', 'c', 'h']);
});

test('what follows through hidden elements moves too', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [
            box('n', 0, 0),
            box('k', 400, 0),
            box('e', 600, 0),
            box('s', 0, 300),
            { ...box('gw', 0, 600), attachment: { side: 'top', ratio: 0.5 } },
            { ...box('o', 0, 0), kind: 'overlay', members: ['n'], hiddenFrames: ['inner'] },
            { ...box('apart', 0, 0), kind: 'overlay', members: ['n'], hiddenFrames: ['inner', 'other'] },
            { ...box('stays', 0, 0), kind: 'overlay', members: ['n'], hiddenFrames: ['band'] },
        ],
        links: [{ id: 'ke', source: 'k', target: 'e', tree: true }, { id: 'egw', source: 'e', target: 'gw', tree: true }],
        carried: { n: ['m'], m: ['constructor', 'inner'], constructor: ['k', 'm'], o: ['inner'], apart: ['inner', 'other'] },
    });
    assert.deepEqual([...table.movingSet(['n'])].sort(), ['e', 'k', 'n', 'o']);
    assert.deepEqual([...table.movingSet(['k'])].sort(), ['e', 'k']);
    assert.deepEqual([...table.movingSet(['s'])], ['s']);
    assert.deepEqual([...table.movingSet(['stays'])].sort(), ['e', 'k', 'n', 'o']);
    const controller = Object.assign(Object.create(DiagramController.prototype), { table });
    assert.deepEqual([['k', 'n'], ['e', 'n'], ['n', 'k'], ['s', 'n']].map(([id, chosen]) => controller.treeCovered(id, new Set([id, chosen]))), [true, true, false, false]);
    table.set({ version: 2, boxes: [box('n', 0, 0), box('k', 400, 0)], links: [] });
    assert.deepEqual([...table.movingSet(['n'])], ['n']);
    assert.ok(!controller.treeCovered('k', new Set(['k', 'n'])));
});

test('a link to a header comes in the tab order between the header and its other end', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [
            { ...box('area', 0, 0), kind: 'group', w: 900, h: 600, selectable: true },
            { ...box('g', 20, 100), kind: 'group', w: 400, h: 40, folded: true, parent: 'area', selectable: true },
            { ...box('b', 600, 100), parent: 'area', selectable: true },
            { ...box('c', 1200, 100), selectable: true },
        ],
        links: [
            { id: 'nb', source: 'n', sourceBand: 'g', target: 'b', selectable: true },
            { id: 'bn', source: 'b', target: 'n', targetBand: 'g', selectable: true },
        ],
    });
    assert.deepEqual(table.tabOrder(null), ['c', 'area', 'g', 'bn', 'nb', 'b']);
});

test('the arrow keys go along a link to a header before a nearer element', () => {
    const left = (selected, link) => new DiagramTable({
        version: 1,
        boxes: [
            { ...box('g', 0, 0), kind: 'group', w: 400, h: 40, folded: true, selectable: true },
            { ...box('near', 450, 0), selectable: true },
            { ...box('b', 1000, 0), selectable: true },
        ],
        links: [link],
    }).neighborOf([selected], null, 'left');
    const out = { id: 'nb', source: 'n', sourceBand: 'g', target: 'b' };
    const back = { id: 'bn', source: 'b', target: 'n', targetBand: 'g' };
    assert.deepEqual([left('b', out), left('b', back), left('nb', out), left('bn', back)], ['g', 'g', 'g', 'g']);
    assert.equal(left('b', { id: 'other', source: 'near', target: 'g' }), 'near');
});

test('moving edges snap to the nearest line, then to the grid', () => {
    const lines = collectLines([box('a', 100, 100), box('b', 300, 200)]);
    assert.deepEqual(snapAxis(lines.x, [96, 147, 197], 8), { delta: 3, value: 150 });
    assert.equal(snapAxis(lines.x, [50], 8), null);
    assert.equal(matchingLines(lines.x, [200, 300]).length, 2);
    assert.equal(gridSnap(14, 10), 10);
    assert.equal(gridSnap(15, 10), 20);
    assert.deepEqual(gridAnchor({ x: 3, y: 4, w: 48, h: 64 }, true), { x: 27, y: 36 });
    assert.deepEqual(gridAnchor({ x: 3, y: 4, w: 48, h: 64 }, false), { x: 3, y: 4 });
});

test('arrow keys step to the next grid line, five lines with shift, and one pixel with alt', () => {
    assert.equal(keyStep(250, 1, 'step', 10), 10);
    assert.equal(keyStep(250, -1, 'step', 10), -10);
    assert.equal(keyStep(253, 1, 'step', 10), 7);
    assert.equal(keyStep(253, -1, 'step', 10), -3);
    assert.equal(keyStep(250, 1, 'large', 10), 50);
    assert.equal(keyStep(253, 1, 'large', 10), 47);
    assert.equal(keyStep(253, -1, 'large', 10), -43);
    assert.ok(Math.abs(keyStep(260 - 1e-9, 1, 'step', 10) - 10) < 1e-6);
    assert.equal(keyStep(253, 1, 'pixel', 10), 1);
    assert.equal(keyStep(253, -1, 'pixel', 10), -1);
    assert.equal(keyStep(253, 1, 'step', 0), 1);
    assert.equal(keyStep(253, -1, 'large', 0), -10);
});

test('reading order puts centers less than 100 apart into one row and reads each row from the left', () => {
    assert.deepEqual(readingOrder([{ id: 'a', x: 300, y: 0 }, { id: 'b', x: 100, y: 90 }, { id: 'c', x: 200, y: 180 }]), ['b', 'c', 'a']);
    assert.deepEqual(readingOrder([{ id: 'low', x: 0, y: 150 }, { id: 'top', x: 500, y: 0 }]), ['top', 'low']);
    assert.deepEqual(readingOrder([{ id: 'b', x: 10, y: 10 }, { id: 'a', x: 10, y: 10 }]), ['a', 'b']);
    assert.deepEqual(readingOrder([]), []);
});

test('reading order moves a nearer and almost level element ahead of the next one', () => {
    assert.deepEqual(readingOrder([{ id: 'a', x: 0, y: 0 }, { id: 'b', x: 50, y: 90 }, { id: 'c', x: 60, y: 0 }]), ['a', 'c', 'b']);
    assert.deepEqual(readingOrder([{ id: 'a', x: 0, y: 0 }, { id: 'b', x: 50, y: 90 }, { id: 'c', x: 60, y: 30 }]), ['a', 'b', 'c']);
});

test('a neighbor has its center past the edge and counts sideways steps more than steps ahead', () => {
    const from = { x: 0, y: 0, w: 100, h: 50 };
    const far = { id: 'far', x: 500, y: 0, w: 100, h: 50 };
    const near = { id: 'near', x: 150, y: 120, w: 100, h: 50 };
    const beside = { id: 'beside', x: 40, y: 100, w: 100, h: 50 };
    assert.equal(neighborInDirection(from, [far, near, beside], 'right'), 'near');
    assert.equal(neighborInDirection(from, [far, { ...near, y: 160 }], 'right'), 'far');
    assert.equal(neighborInDirection(from, [beside], 'right'), null);
    assert.equal(neighborInDirection(from, [far, near], 'left'), null);
    assert.equal(neighborInDirection(from, [beside], 'down'), 'beside');
});

test('a neighbor larger than the current element counts as slid toward it', () => {
    const from = { x: 0, y: 0, w: 100, h: 50 };
    const wide = { id: 'wide', x: -500, y: 200, w: 1200, h: 50 };
    const small = { id: 'small', x: 300, y: 150, w: 100, h: 50 };
    assert.equal(neighborInDirection(from, [wide, small], 'down'), 'wide');
    assert.equal(neighborInDirection({ x: 0, y: 0, w: 50, h: 50 }, [{ id: 'long', x: 100, y: 0, w: 400, h: 50 }, { id: 'short', x: 160, y: 0, w: 50, h: 50 }], 'right'), 'long');
    assert.equal(neighborInDirection({ x: 0, y: 0, w: 0, h: 0 }, [{ id: 'cell', x: -10, y: 20, w: 20, h: 20 }], 'down'), 'cell');
    assert.equal(neighborInDirection({ x: 0, y: 0, w: 0, h: 0 }, [{ id: 'cell', x: -10, y: 20, w: 20, h: 20 }], 'right'), null);
});

test('cone keeps only what is within 45 degrees', () => {
    const from = { x: 0, y: 0, w: 100, h: 100 };
    const side = { id: 'side', x: 400, y: 160, w: 100, h: 100 };
    assert.equal(neighborInDirection(from, [side], 'down'), 'side');
    assert.equal(neighborInDirection(from, [side], 'down', true), null);
    assert.equal(neighborInDirection(from, [{ id: 'diagonal', x: 150, y: 150, w: 100, h: 100 }], 'down', true), 'diagonal');
    assert.equal(neighborInDirection(from, [{ id: 'past', x: 151, y: 150, w: 100, h: 100 }], 'down', true), null);
    assert.equal(neighborInDirection(from, [{ id: 'wide', x: 100, y: 150, w: 400, h: 100 }], 'down', true), 'wide');
    assert.equal(neighborInDirection(from, [{ id: 'up', x: 150, y: -150, w: 100, h: 100 }], 'up', true), 'up');
    assert.equal(neighborInDirection(from, [{ id: 'left', x: -160, y: 100, w: 100, h: 100 }], 'left', true), 'left');
    assert.equal(neighborInDirection(from, [{ id: 'right', x: 160, y: 161, w: 100, h: 100 }], 'right', true), null);
});

test('reveal moves the view just enough to keep the margin', () => {
    const view = { zoom: 1, x: 0, y: 0 };
    assert.deepEqual(revealShift(view, 800, 600, { x: 100, y: 100, width: 50, height: 50 }, 40, true), { x: 0, y: 0 });
    assert.deepEqual(revealShift(view, 800, 600, { x: 40, y: 510, width: 50, height: 50 }, 40, true), { x: 0, y: 0 });
    assert.deepEqual(revealShift(view, 800, 600, { x: 10, y: 580, width: 50, height: 10 }, 40, true), { x: 30, y: -30 });
    assert.deepEqual(revealShift(view, 800, 600, { x: 760, y: -20, width: 50, height: 10 }, 40, true), { x: -50, y: 60 });
    assert.deepEqual(revealShift({ zoom: 2, x: -100, y: 50 }, 800, 600, { x: 20, y: 10, width: 10, height: 10 }, 40, true), { x: 100, y: 0 });
    assert.deepEqual(revealShift(view, 800, 600, { x: 39.995, y: 100, width: 50, height: 50 }, 40, true), { x: 0, y: 0 });
});

test('reveal centers what does not fit and otherwise keeps the view covered', () => {
    const view = { zoom: 1, x: 0, y: 0 };
    assert.deepEqual(revealShift(view, 800, 600, { x: 0, y: 100, width: 760, height: 50 }, 40, true), { x: 20, y: 0 });
    assert.deepEqual(revealShift(view, 800, 600, { x: -300, y: 0, width: 1000, height: 700 }, 40, true), { x: 200, y: -50 });
    assert.deepEqual(revealShift(view, 800, 600, { x: 0, y: 100, width: 760, height: 50 }, 40, false), { x: 0, y: 0 });
    assert.deepEqual(revealShift(view, 800, 600, { x: 100, y: 100, width: 760, height: 50 }, 40, false), { x: -60, y: 0 });
    assert.deepEqual(revealShift(view, 800, 600, { x: -200, y: 100, width: 900, height: 50 }, 40, false), { x: 60, y: 0 });
});

test('follow adds only what the move pushes out', () => {
    const view = { zoom: 1, x: 0, y: 0 };
    const at = (x, width = 50) => ({ x, y: 100, width, height: 50 });
    assert.deepEqual(followShift(view, 800, 600, at(50), at(30), 40), { x: 10, y: 0 });
    assert.deepEqual(followShift(view, 800, 600, at(30), at(20), 40), { x: 10, y: 0 });
    assert.deepEqual(followShift(view, 800, 600, at(30), at(35), 40), { x: 0, y: 0 });
    assert.deepEqual(followShift(view, 800, 600, at(700), at(720), 40), { x: -10, y: 0 });
    assert.deepEqual(followShift(view, 800, 600, at(300, 760), at(290, 760), 40), { x: 0, y: 0 });
    assert.deepEqual(followShift(view, 800, 600, at(300, 760), at(310, 760), 40), { x: -10, y: 0 });
});

test('the view pans at an edge only after the pointer has been away from it or moves toward it', () => {
    const away = { ready: false, from: null };
    assert.equal(aimAxis(away, -8, 20, 4), 0);
    assert.equal(aimAxis(away, -4, 30, 4), 0);
    assert.equal(aimAxis(away, 0, 50, 4), 0);
    assert.equal(aimAxis(away, -8, 20, 4), -8);
    const toward = { ready: false, from: null };
    assert.equal(aimAxis(toward, 8, 780, 8), 0);
    assert.equal(aimAxis(toward, 9, 785, 8), 0);
    assert.equal(aimAxis(toward, 6, 772, 8), 0);
    assert.equal(aimAxis(toward, 10, 788, 8), 10);
    assert.equal(aimAxis(toward, 6, 772, 8), 6);
});

test('near ties go to a successor, then a predecessor, then the element nearer the center line, then reading order', () => {
    const from = { x: 0, y: 0, w: 50, h: 50 };
    const other = { id: 'other', x: 200, y: 0, w: 50, h: 50, rank: 2 };
    const source = { id: 'source', x: 210, y: 0, w: 50, h: 50, rank: 1 };
    const target = { id: 'target', x: 215, y: 0, w: 50, h: 50, rank: 0 };
    assert.equal(neighborInDirection(from, [other, source, target], 'right'), 'target');
    assert.equal(neighborInDirection(from, [other, source], 'right'), 'source');
    assert.equal(neighborInDirection(from, [other, { ...source, x: 230 }], 'right'), 'other');
    assert.equal(neighborInDirection(from, [{ id: 'up', x: 200, y: -10, w: 50, h: 50 }, { id: 'level', x: 205, y: 0, w: 50, h: 50 }], 'right'), 'level');
    assert.equal(neighborInDirection(from, [{ id: 'b', x: 200, y: 10, w: 50, h: 50 }, { id: 'a', x: 200, y: -10, w: 50, h: 50 }], 'right'), 'a');
    assert.equal(neighborInDirection(from, [{ id: 'b', x: 200, y: 10, w: 50, h: 50 }, { id: 'a', x: 200, y: -10, w: 50, h: 50 }], 'left'), null);
});

test('a linked element outside 45 degrees does not win a near tie among all elements', () => {
    const square = (id, x, y) => ({ id, kind: 'node', x, y, w: 50, h: 50, selectable: true });
    const boxes = [square('from', 0, 0), square('linked', 100, 110), square('ahead', 372, 0)];
    const linked = new DiagramTable({ version: 1, boxes, links: [{ id: 'link', source: 'from', target: 'linked' }] });
    const plain = new DiagramTable({ version: 1, boxes, links: [] });
    assert.equal(linked.neighborOf(['from'], { x: 0, y: 0 }, 'right'), 'ahead');
    assert.equal(plain.neighborOf(['from'], { x: 0, y: 0 }, 'right'), 'ahead');
    assert.equal(linked.neighborOf(['from'], { x: 0, y: 0 }, 'down'), 'linked');
});

test('a long press comes after the moves that a frozen page delivers late', (t) => {
    t.mock.timers.enable({ apis: ['setTimeout'] });
    let runs = 0;
    startLongPress({}, () => { runs += 1; });
    t.mock.timers.tick(600);
    assert.equal(runs, 0);
    t.mock.timers.tick(100);
    assert.equal(runs, 1);
});

test('a long press takes 400 ms and stops with its press at any time before', (t) => {
    t.mock.timers.enable({ apis: ['setTimeout'] });
    let runs = 0;
    const start = (time) => {
        const press = {};
        startLongPress(press, () => { runs += 1; });
        t.mock.timers.tick(Math.min(time, 300));
        t.mock.timers.tick(Math.max(time - 300, 0));
        return press;
    };
    start(399);
    assert.equal(runs, 0);
    t.mock.timers.tick(1);
    assert.equal(runs, 1);
    for (const time of [200, 350]) {
        clearTimeout(start(time).timer);
        t.mock.timers.tick(1000);
    }
    assert.equal(runs, 1);
});

test('grid tiles draw a major line every interval lines, away from the cut edges of the tile', () => {
    assert.deepEqual(gridTile('lines', 10, 1, 4, 2), {
        size: 40,
        offset: -5,
        shapes: [
            { tag: 'path', class: 'mussel-diagram-grid-major', d: 'M5,0V40M0,5H40', 'stroke-width': 2 },
            { tag: 'path', class: 'mussel-diagram-grid-minor', d: 'M15,0V40M0,15H40M25,0V40M0,25H40M35,0V40M0,35H40', 'stroke-width': 1 },
        ],
    });
    assert.deepEqual(gridTile('lines', 20, 0.5, 3, 2).shapes.map((s) => s['stroke-width']), [4, 2]);
    assert.deepEqual(gridTile('lines', 10, 1, 0, 2), {
        size: 10,
        offset: -5,
        shapes: [{ tag: 'path', class: 'mussel-diagram-grid-minor', d: 'M5,0V10M0,5H10', 'stroke-width': 1 }],
    });
});

test('pages start at the origin and cover the boxes', () => {
    const page = { width: 100, height: 50 };
    const all = { x: -1000, y: -1000, w: 3000, h: 3000 };
    const empty = { left: Infinity, top: Infinity, right: -Infinity, bottom: -Infinity };
    assert.equal(pagePath(empty, page, all, 1, 10), 'M0,0V50M100,0V50M0,0H100M0,50H100');
    assert.equal(pagePath({ left: -30, top: 10, right: 250, bottom: 120 }, page, all, 1, 10), 'M-100,0V150M0,0V150M100,0V150M200,0V150M300,0V150M-100,0H300M-100,50H300M-100,100H300M-100,150H300');
    assert.equal(pagePath({ left: -150, top: -60, right: 250, bottom: 120 }, page, all, 1, 10), 'M-200,-100V150M-100,-100V150M0,-100V150M100,-100V150M200,-100V150M300,-100V150M-200,-100H300M-200,-50H300M-200,0H300M-200,50H300M-200,100H300M-200,150H300');
});

test('pages draw only the lines in view and keep the dashes where the lines start', () => {
    const page = { width: 800, height: 600 };
    assert.equal(pagePath({ left: 0, top: 0, right: 1e12, bottom: 40 }, page, { x: 0, y: 0, w: 1600, h: 900 }, 1, 10), 'M0,0V600M800,0V600M1600,0V600M0,0H1600M0,600H1600');
    assert.equal(pagePath({ left: 0, top: 0, right: 10000, bottom: 40 }, page, { x: 1234.5, y: -10, w: 1000, h: 700 }, 2, 10), 'M1600,0V600M1230,0H2234.5M1230,600H2234.5');
    assert.equal(pagePath({ left: 0, top: 0, right: 10000, bottom: 40 }, page, { x: 1234.5, y: -10, w: 1000, h: 700 }, 2, 0), 'M1600,0V600M1234.5,0H2234.5M1234.5,600H2234.5');
});

test('pages too small on screen keep only the outer frame', () => {
    assert.equal(pagePath({ left: 0, top: 0, right: 4000, bottom: 3000 }, { width: 800, height: 600 }, { x: -100, y: -100, w: 100000, h: 100000 }, 0.001, 10), 'M0,0V3000M4000,0V3000M0,0H4000M0,3000H4000');
    assert.equal(pagePath({ left: -1e12, top: -1e12, right: 1e12, bottom: 1e12 }, { width: 1e-9, height: 1e-9 }, { x: 0, y: 0, w: 1000, h: 1000 }, 1, 10), '');
});

test('the dash period sums the dash list and repeats a list of odd length', () => {
    assert.equal(dashPeriod('6px, 4px'), 10);
    assert.equal(dashPeriod('5px'), 10);
    assert.equal(dashPeriod('none'), 0);
});

test('grid tiles of dots mark one major dot every interval', () => {
    const tile = gridTile('dots', 10, 2, 3, 4);
    assert.equal(tile.size, 30);
    assert.equal(tile.shapes.length, 9);
    assert.deepEqual(tile.shapes[0], { tag: 'circle', class: 'mussel-diagram-grid-major', cx: 5, cy: 5, r: 0.5 });
    assert.equal(tile.shapes.filter((s) => s.class === 'mussel-diagram-grid-major').length, 1);
    assert.equal(gridTile('dots', 10, 1, 0, 2).shapes.filter((s) => s.class === 'mussel-diagram-grid-major').length, 0);
});

test('resizing keeps the minimum size and the children inside', () => {
    const edges = resizeEdges({ x: 0, y: 0, w: 100, h: 100 }, 'nw', 90, 95);
    assert.deepEqual(limitResize(edges, 'nw', { minW: 20, minH: 20, inner: null }), { x: 80, y: 80, w: 20, h: 20 });
    const inner = { left: 10, top: 10, right: 70, bottom: 70 };
    assert.deepEqual(limitResize(resizeEdges({ x: 0, y: 0, w: 100, h: 100 }, 'e', -60, 0), 'e', { minW: 10, minH: 10, inner }), { x: 0, y: 0, w: 70, h: 100 });
});

test('the largest size of the type stops a resize and gives way to the smallest size and to the content', () => {
    const box = { x: 0, y: 0, w: 100, h: 50 };
    const resize = (handle, dx, dy, limits) => limitResize(resizeEdges(box, handle, dx, dy), handle, { minW: 10, minH: 10, inner: null, ...limits });
    const most = { maxW: 160, maxH: 80 };
    assert.deepEqual(resize('se', 300, 200, most), { x: 0, y: 0, w: 160, h: 80 });
    assert.deepEqual(resize('nw', -300, -200, most), { x: -60, y: -30, w: 160, h: 80 });
    assert.deepEqual(resize('e', 300, 0, { maxW: 160 }), { x: 0, y: 0, w: 160, h: 50 });
    assert.deepEqual(resize('s', 0, 300, { maxW: 60 }), { x: 0, y: 0, w: 100, h: 350 });
    assert.deepEqual(resize('e', 1, 0, { maxW: 60 }), { x: 0, y: 0, w: 60, h: 50 });
    assert.deepEqual(resize('e', 300, 0, { minW: 200, maxW: 160 }), { x: 0, y: 0, w: 200, h: 50 });
    const inner = { left: -40, top: 10, right: 180, bottom: 40 };
    assert.deepEqual(resize('e', 300, 0, { ...most, inner }), { x: 0, y: 0, w: 180, h: 50 });
    assert.deepEqual(resize('w', -300, 0, { maxW: 110, inner }), { x: -40, y: 0, w: 140, h: 50 });
    const keep = (handle, dx, dy, limits, axis) => aspectResize(box, handle, resizeEdges(box, handle, dx, dy), { minW: 10, minH: 10, inner: null, ...limits }, axis);
    assert.deepEqual(keep('se', 300, 0, most, 'x'), { x: 0, y: 0, w: 160, h: 80 });
    assert.deepEqual(keep('se', 300, 0, { maxH: 60 }, 'x'), { x: 0, y: 0, w: 120, h: 60 });
    assert.deepEqual(keep('se', 300, 0, { maxW: 120 }, 'x'), { x: 0, y: 0, w: 120, h: 60 });
    assert.deepEqual(keep('se', 300, 0, { ...most, inner }, 'x'), { x: 0, y: 0, w: 180, h: 90 });
});

test('a group of a type that is selected first is chosen before what is in it', () => {
    const box = (id, parent, type = 'node', extra = {}) => ({ id, kind: type === 'node' ? 'node' : 'group', type, parent, x: 0, y: 0, w: 10, h: 10, selectable: true, ...extra });
    const link = (id, source, target) => ({ id, source, target, selectable: true });
    const table = new DiagramTable({
        version: 1,
        boxes: [box('frame', null, 'frame'), box('part', 'frame', 'part'), box('inner', 'part', 'part'), box('a', 'part'), box('b', 'part'), box('deep', 'inner'), box('fixed', 'part', 'node', { selectable: false }), box('bare', 'part', 'part', { selectable: false }), box('leaf', 'bare'), box('out', 'frame')],
        links: [link('ab', 'a', 'b'), link('ad', 'a', 'deep'), link('ao', 'a', 'out')],
    });
    const types = new Map([['part', { selectsFirst: true }], ['frame', {}], ['node', {}]]);
    const aim = (id, selection, descends = false) => table.holderFirst(id, new Set(selection), types, descends);
    assert.deepEqual(['a', 'deep', 'inner', 'ab', 'ad', 'fixed', 'leaf', 'part', 'out', 'ao', 'frame'].map((id) => aim(id, [])), ['part', 'part', 'part', 'part', 'part', 'part', 'part', 'part', 'out', 'ao', 'frame']);
    assert.deepEqual(['a', 'deep', 'ab', 'ad', 'fixed', 'leaf'].map((id) => aim(id, ['part'], true)), ['a', 'inner', 'ab', 'ad', 'part', 'leaf']);
    assert.deepEqual(['a', 'deep'].map((id) => aim(id, ['part'])), ['part', 'part']);
    assert.deepEqual(['a', 'deep'].map((id) => aim(id, ['part', 'out'], true)), ['part', 'part']);
    assert.deepEqual(['b', 'deep', 'ab', 'part'].map((id) => aim(id, ['a'])), ['b', 'inner', 'ab', 'part']);
    assert.deepEqual(['b', 'deep'].map((id) => aim(id, ['ab'])), ['b', 'inner']);
    assert.equal(aim('deep', ['inner'], true), 'deep');
    assert.equal(aim('a', ['ao']), 'part');
    assert.equal(aim('a', ['frame']), 'part');
    assert.equal(aim('gone', []), 'gone');
});

test('the wheel is left to the page without focus only when the view asks for it', (t) => {
    const controller = Object.create(DiagramController.prototype);
    let active = 'outside';
    withGlobals(t, { document: { get activeElement() { return active; } } });
    Object.assign(controller, { options: {}, root: { contains: (element) => element === 'inside' }, external: null });
    assert.ok(controller.takesWheel());
    controller.options.wheelRequiresFocus = true;
    assert.ok(!controller.takesWheel());
    active = 'inside';
    assert.ok(controller.takesWheel());
    active = 'outside';
    controller.external = {};
    assert.ok(controller.takesWheel());
});

function glidingController(t, { reduced = false, hidden = false } = {}) {
    const frames = [];
    const calls = [];
    const controller = Object.create(DiagramController.prototype);
    withGlobals(t, {
        document: { hidden },
        matchMedia: () => ({ matches: reduced }),
        requestAnimationFrame: (callback) => frames.push(callback),
        cancelAnimationFrame(id) { frames.fill(null, Math.max(id - 1, 0), id); },
    });
    Object.assign(controller, {
        options: { animationDuration: 200, minZoom: 0.1, maxZoom: 4, panBounds: null },
        root: { dataset: { attached: '' } },
        size: { width: 1000, height: 600 },
        view: { zoom: 1, x: 0, y: 0 },
        stage: { style: { transform: '' } },
        gesture: null,
        glide: null,
        unrounded: null,
        applyView() { },
        placeSelectionBar() { },
        refreshOverviews() { },
        tellGrasp() { },
        scheduleSettle() { calls.push('settle'); },
        dotnet: { invokeMethodAsync(name, ...args) { calls.push([name, ...args]); return Promise.resolve(); } },
    });
    const go = (view) => {
        const left = controller.leaveView();
        controller.view = view;
        controller.enterView(left);
    };
    const tick = (now) => frames.splice(0).forEach((frame) => frame?.(now));
    return { controller, calls, frames, go, tick, shown: () => composeView(controller.view, controller.gesture) };
}

const near = (actual, expected) => ['zoom', 'x', 'y'].forEach((key) => assert.ok(Math.abs(actual[key] - expected[key]) < 1e-6, `${key}: ${actual[key]} is not ${expected[key]}`));

test('a move of the view starts fast and ends on its target', () => {
    const from = { zoom: 1, x: 0, y: 100 };
    const to = { zoom: 2, x: -400, y: 0 };
    near(glideView(from, to, 0), from);
    near(glideView(from, to, 0.5), { zoom: 1.875, x: -350, y: 12.5 });
    near(glideView(from, to, 1), to);
});

test('the view is told its target first and then moves to it', async (t) => {
    const { controller, calls, go, tick, shown } = glidingController(t);
    go({ zoom: 2, x: -1000, y: -600 });
    assert.deepEqual(calls, [['OnViewportGlided', 2, -1000, -600, 1000, 600, -0, -0, 1000, 600]]);
    near(shown(), { zoom: 1, x: 0, y: 0 });
    await Promise.resolve();
    await Promise.resolve();
    tick(1000);
    near(shown(), { zoom: 1, x: 0, y: 0 });
    tick(1100);
    near(shown(), { zoom: 1.875, x: -875, y: -525 });
    const covered = controller.coveredArea();
    assert.deepEqual([covered.x + 0, covered.y + 0, covered.w, covered.h], [0, 0, 1000, 600]);
    tick(1200);
    assert.equal(controller.glide, null);
    assert.equal(controller.stage.style.transform, '');
    near(shown(), { zoom: 2, x: -1000, y: -600 });
    assert.deepEqual(calls.slice(1), [['OnGlideEnded']]);
});

test('another move goes on from the place the view has reached', async (t) => {
    const { controller, calls, go, tick, shown } = glidingController(t);
    go({ zoom: 1, x: -800, y: 0 });
    await Promise.resolve();
    await Promise.resolve();
    tick(1000);
    tick(1100);
    assert.deepEqual(controller.leaveView(), { view: { zoom: 1, x: -700, y: 0 }, running: true });
    near(controller.view, { zoom: 1, x: -800, y: 0 });
    controller.glide = null;
    controller.view = { zoom: 1, x: -700, y: 0 };
    go({ zoom: 1, x: -900, y: 0 });
    near(shown(), { zoom: 1, x: -700, y: 0 });
    assert.deepEqual(calls.at(-1), ['OnViewportGlided', 1, -900, 0, 1000, 600, 700, -0, 1000, 600]);
    controller.leaveView();
});

test('the pointer stops a move of the view where it is and a key finishes it', async (t) => {
    const { controller, calls, go, tick } = glidingController(t);
    go({ zoom: 1, x: -800, y: 0 });
    await Promise.resolve();
    await Promise.resolve();
    tick(1000);
    tick(1100);
    controller.foldGesture();
    assert.equal(controller.glide, null);
    near(controller.view, { zoom: 1, x: -700, y: 0 });
    assert.equal(calls.at(-1), 'settle');
    go({ zoom: 1, x: 0, y: 0 });
    controller.arrive();
    assert.equal(controller.glide, null);
    near(controller.view, { zoom: 1, x: 0, y: 0 });
    assert.deepEqual(calls.at(-1), ['OnGlideEnded']);
});

test('the grid is never thicker than a line while the view zooms out', (t) => {
    const { controller, go } = glidingController(t);
    assert.equal(controller.strokeZoom(), 1);
    go({ zoom: 0.2, x: 0, y: 0 });
    assert.equal(controller.strokeZoom(), 1);
    controller.endGlide();
    assert.equal(controller.strokeZoom(), 0.2);
    go({ zoom: 2, x: 0, y: 0 });
    assert.equal(controller.strokeZoom(), 2);
    controller.leaveView();
});

test('a move that was stopped does not start again when the view answers late', async (t) => {
    const { controller, frames, go } = glidingController(t);
    go({ zoom: 1, x: -800, y: 0 });
    controller.foldGesture();
    await Promise.resolve();
    await Promise.resolve();
    assert.equal(frames.length, 0);
    go({ zoom: 1, x: -800, y: 0 });
    await Promise.resolve();
    await Promise.resolve();
    controller.foldGesture();
    assert.deepEqual(frames, [null]);
});

test('a move of the view does not wait long for the answer and starts once', async (t) => {
    t.mock.timers.enable({ apis: ['setTimeout'] });
    const { controller, frames, go } = glidingController(t);
    let answer;
    controller.dotnet = { invokeMethodAsync: () => new Promise((resolve) => { answer = resolve; }) };
    go({ zoom: 1, x: -800, y: 0 });
    t.mock.timers.tick(99);
    assert.equal(frames.length, 0);
    t.mock.timers.tick(1);
    assert.equal(frames.length, 1);
    answer();
    await Promise.resolve();
    await Promise.resolve();
    assert.equal(frames.length, 1);
    controller.leaveView();
});

test('a move that follows a running move starts without waiting', (t) => {
    const { controller, frames, go, tick } = glidingController(t);
    controller.enterView({ view: { zoom: 1, x: 500, y: 0 }, running: true });
    assert.equal(frames.length, 1);
    const start = controller.glide.start;
    assert.ok(start > 0);
    tick(start + 201);
    assert.equal(controller.glide, null);
    go({ zoom: 1, x: 0.2, y: 0 });
    assert.equal(controller.glide, null);
});

test('a move of the view stays inside the bounds of the view', (t) => {
    const { controller, go } = glidingController(t);
    controller.options.panBounds = { x: 0, y: 0, width: 1500, height: 600 };
    go({ zoom: 1, x: -800, y: 0 });
    near(controller.view, { zoom: 1, x: -500, y: 0 });
    controller.leaveView();
});

test('the view moves at once with reduced motion, without a duration, hidden or during a gesture', (t) => {
    const jumps = (setup, change = () => { }) => {
        const { controller, calls, go } = glidingController(t, setup);
        change(controller);
        go({ zoom: 1, x: -800, y: 0 });
        assert.equal(controller.gesture, null);
        assert.deepEqual(calls, [['OnViewportChanged', 1, -800, 0, 1000, 600]]);
        return !controller.glide;
    };
    assert.ok(jumps({ reduced: true }));
    assert.ok(jumps({ hidden: true }));
    assert.ok(jumps({}, (controller) => { controller.options.animationDuration = 0; }));
    assert.ok(jumps({}, (controller) => { controller.root.dataset = {}; }));
    for (const name of ['drag', 'press', 'pan', 'pinch', 'editor', 'external', 'linking', 'placing']) {
        assert.ok(jumps({}, (controller) => { controller[name] = {}; }), name);
    }
});

test('a scroll bar tells which part of the diagram is shown', () => {
    assert.equal(scrollBarSpan(0, 1000, 0, 1000, 400, 1), null);
    assert.equal(scrollBarSpan(0, 1000.2, 0, 1000, 400, 1), null);
    assert.equal(scrollBarSpan(0, 1000, 0, 500, 20, 1), null);
    assert.equal(scrollBarSpan(0, 1000, 0, NaN, 400, 1), null);
    assert.deepEqual(scrollBarSpan(-500, 2000, 0, 1000, 400, 1), { offset: 100, length: 200, scale: 5 });
    assert.deepEqual(scrollBarSpan(0, 2000, 1000, 1000, 400, 1), { offset: 200, length: 200, scale: 5 });
    const small = scrollBarSpan(0, 100000, 99000, 1000, 400, 1);
    assert.equal(small.length, 24);
    assert.ok(Math.abs(small.offset + small.length - 400) < 1e-9);
});

test('shift keeps a move on the axis it moves most along unless the type fixes one', () => {
    assert.deepEqual(moveLock(30, 10, null, false), { x: false, y: false });
    assert.deepEqual(moveLock(30, 10, null, true), { x: false, y: true });
    assert.deepEqual(moveLock(10, -30, null, true), { x: true, y: false });
    assert.deepEqual(moveLock(10, 10, null, true), { x: true, y: false });
    assert.deepEqual(moveLock(10, 30, { x: false, y: true }, true), { x: false, y: true });
    assert.deepEqual(moveLock(10, 30, { x: true, y: false }, false), { x: true, y: false });
});

test('the axis of a move comes from the moving boxes and the members of overlays', () => {
    const table = new DiagramTable({
        version: 1,
        boxes: [
            { ...box('rail', 0, 0), type: 'rail' },
            { ...box('lift', 200, 0), type: 'lift' },
            { ...box('plain', 400, 0), type: 'plain' },
            { ...box('group', 0, 200), kind: 'group', type: 'plain' },
            { ...box('inner', 10, 210), type: 'rail', parent: 'group' },
            { ...box('team', 0, 0), kind: 'overlay', type: 'plain', members: ['lift', 'plain'] },
        ],
        links: [],
    });
    const schema = { types: new Map([['rail', { axis: 'x' }], ['lift', { axis: 'y' }], ['plain', {}]]) };
    assert.deepEqual(axisLock(table, schema, ['rail']), { x: false, y: true });
    assert.deepEqual(axisLock(table, schema, ['team']), { x: true, y: false });
    assert.deepEqual(axisLock(table, schema, ['rail', 'team']), { x: true, y: true });
    assert.deepEqual(axisLock(table, schema, ['plain', 'group']), { x: false, y: false });
    assert.deepEqual(axisLock(table, schema, ['group', 'inner']), { x: false, y: false });
});

test('a resize that keeps the ratio holds the corner or the edge across from the handle', () => {
    const box = { x: 100, y: 100, w: 100, h: 50 };
    const limits = { minW: 10, minH: 10, inner: null };
    const resize = (handle, dx, dy) => {
        const edges = resizeEdges(box, handle, dx, dy);
        return aspectResize(box, handle, edges, limits, aspectAxis(box, handle, edges));
    };
    assert.deepEqual(resize('se', 100, 10), { x: 100, y: 100, w: 200, h: 100 });
    assert.deepEqual(resize('se', 10, 50), { x: 100, y: 100, w: 200, h: 100 });
    assert.deepEqual(resize('nw', -100, 0), { x: 0, y: 50, w: 200, h: 100 });
    assert.deepEqual(resize('ne', 0, -50), { x: 100, y: 50, w: 200, h: 100 });
    assert.deepEqual(resize('sw', -100, 0), { x: 0, y: 100, w: 200, h: 100 });
    assert.deepEqual(resize('e', 100, 40), { x: 100, y: 100, w: 200, h: 100 });
    assert.deepEqual(resize('w', -100, 0), { x: 0, y: 100, w: 200, h: 100 });
    assert.deepEqual(resize('n', 30, -50), { x: 100, y: 50, w: 200, h: 100 });
    assert.deepEqual(resize('s', 0, 50), { x: 100, y: 100, w: 200, h: 100 });
});

test('a resize that keeps the ratio stops at the minimum size and the children', () => {
    const box = { x: 0, y: 0, w: 100, h: 50 };
    assert.deepEqual(aspectResize(box, 'se', resizeEdges(box, 'se', -95, -45), { minW: 10, minH: 20, inner: null }, 'x'), { x: 0, y: 0, w: 40, h: 20 });
    const inner = { left: 10, top: 10, right: 60, bottom: 45 };
    assert.deepEqual(aspectResize(box, 'e', resizeEdges(box, 'e', -60, 0), { minW: 10, minH: 10, inner }, 'x'), { x: 0, y: 0, w: 90, h: 45 });
    assert.deepEqual(aspectResize(box, 'nw', resizeEdges(box, 'nw', 80, 40), { minW: 10, minH: 10, inner }, 'x'), { x: 10, y: 5, w: 90, h: 45 });
});

test('connections follow the declared rules', () => {
    const port = (id, direction, extra) => ({ id, side: direction === 'in' ? 'left' : 'right', ratio: 0.5, offset: 0, direction, ...extra });
    const node = (id, type, ports, extra) => ({ id, type, kind: 'node', x: 0, y: 0, w: 100, h: 50, registered: true, connectable: true, whole: !ports, ports, ...extra });
    const table = new DiagramTable({
        version: 1,
        boxes: [
            node('a', 'svc', [port('in', 'in', { max: 1 }), port('out', 'out')]),
            node('b', 'svc', [port('in', 'in', { max: 1 }), port('out', 'out')]),
            node('c', 'box', null),
            node('d', 'box', null, { connectable: false }),
            node('e', 'box', null, { registered: false }),
        ],
        links: [{ id: 'ab', type: 'arrow', source: 'a', sourcePort: 'out', target: 'b', targetPort: 'in' }],
    });
    const schema = { types: new Map(), linkTypes: new Map([['arrow', { allowSelf: false, allowDuplicate: false, allowCrossParent: true, allowCycles: false }]]) };
    const check = (source, target) => checkConnection(table, schema, source, target, 'arrow', null);
    assert.equal(check({ element: 'a', port: 'in' }, { element: 'b', port: 'in' }), 'direction');
    assert.equal(check({ element: 'c', port: null }, { element: 'b', port: 'in' }), 'limit');
    assert.equal(check({ element: 'a', port: 'out' }, { element: 'b', port: 'in' }), 'limit');
    assert.equal(check({ element: 'b', port: 'out' }, { element: 'a', port: 'in' }), 'cycle');
    assert.equal(check({ element: 'c', port: null }, { element: 'd', port: null }), 'permission');
    assert.equal(check({ element: 'c', port: null }, { element: 'e', port: null }), 'noConnectionPoint');
    assert.equal(check({ element: 'c', port: null }, { element: 'c', port: null }), 'selfOrDuplicate');
    assert.equal(checkConnection(table, schema, { element: 'a', port: 'out' }, { element: 'b', port: 'in' }, 'arrow', 'ab'), null);
});

test('a connection from an element hidden in a collapsed group is checked only where the script knows the ends', () => {
    const port = (id, direction, extra) => ({ id, side: 'left', ratio: 0.5, offset: 0, direction, ...extra });
    const node = (id, ports, extra) => ({ id, type: 'box', kind: 'node', x: 0, y: 0, w: 100, h: 50, registered: true, connectable: true, whole: !ports, ports, ...extra });
    const table = new DiagramTable({
        version: 1,
        boxes: [node('g', null, { kind: 'group', folded: true, connectable: false }), node('a', null), node('b', [port('in', 'in', { max: 1 }), port('out', 'out')], { parent: 'p' }), node('c', null, { connectable: false })],
        links: [{ id: 'na', type: 'arrow', source: 'n', sourceBand: 'g', target: 'a' }, { id: 'ab', type: 'arrow', source: 'a', target: 'b', targetPort: 'in' }],
    });
    const schema = { types: new Map(), linkTypes: new Map([['arrow', { allowSelf: false, allowDuplicate: false, allowCrossParent: false, allowCycles: false }]]) };
    const hidden = { element: 'n', port: null, band: 'g' };
    const check = (source, target, except = null) => checkConnection(table, schema, source, target, 'arrow', except);
    assert.equal(check(hidden, { element: 'a', port: null }, 'na'), null);
    assert.equal(check(hidden, { element: 'a', port: null }), 'selfOrDuplicate');
    assert.equal(check(hidden, { element: 'b', port: 'in' }, 'na'), 'limit');
    assert.equal(check(hidden, { element: 'b', port: 'out' }, 'na'), 'direction');
    assert.equal(check(hidden, { element: 'b', port: null }, 'na'), 'noConnectionPoint');
    assert.equal(check(hidden, { element: 'c', port: null }, 'na'), 'permission');
    assert.equal(check({ element: 'a', port: null }, hidden), 'cycle');
});

test('a link drawn from an in port ends there and takes the link type of the port where it starts', () => {
    const port = (id, direction, linkType) => ({ id, side: 'left', ratio: 0.5, offset: 0, direction, linkType });
    const node = (id, ports) => ({ id, type: 'box', kind: 'node', x: 0, y: 0, w: 100, h: 50, registered: true, connectable: true, whole: !ports, ports });
    const table = new DiagramTable({
        version: 1,
        boxes: [node('a', [port('typed', 'out', 'data'), port('plain', 'out')]), node('b', [port('in', 'in', 'unused'), port('both', 'both', 'unused')]), node('c', null)],
        links: [],
    });
    const end = (element, id = null) => ({ element, port: id });
    const between = (from, to) => linkBetween(table, from, to, 'flow');
    assert.deepEqual(between(end('b', 'in'), end('a', 'typed')), { source: end('a', 'typed'), target: end('b', 'in'), linkType: 'data' });
    assert.deepEqual(between(end('b', 'in'), end('a', 'plain')), { source: end('a', 'plain'), target: end('b', 'in'), linkType: 'flow' });
    assert.deepEqual(between(end('b', 'in'), end('c')), { source: end('c'), target: end('b', 'in'), linkType: 'flow' });
    assert.deepEqual(between(end('b', 'in'), {}), { source: {}, target: end('b', 'in'), linkType: 'flow' });
    assert.deepEqual(between(end('a', 'typed'), end('b', 'in')), { source: end('a', 'typed'), target: end('b', 'in'), linkType: 'flow' });
    assert.deepEqual(between(end('b', 'both'), end('a', 'typed')), { source: end('b', 'both'), target: end('a', 'typed'), linkType: 'flow' });
    assert.deepEqual(between(end('c'), end('b', 'in')), { source: end('c'), target: end('b', 'in'), linkType: 'flow' });
});

test('nesting follows the allowed parents and children', () => {
    const schema = {
        types: new Map([
            ['db', { name: 'db', parents: ['subnet'], topLevel: false }],
            ['subnet', { name: 'subnet', children: ['db'] }],
            ['vpc', { name: 'vpc' }],
            ['web', { name: 'web' }],
        ]),
    };
    const group = (type, extra) => ({ id: type, type, kind: 'group', registered: true, ...extra });
    assert.equal(canNest(schema, 'db', group('subnet')), true);
    assert.equal(canNest(schema, 'db', group('vpc')), false);
    assert.equal(canNest(schema, 'web', group('subnet')), false);
    assert.equal(canNest(schema, 'web', group('vpc')), true);
    assert.equal(canNest(schema, 'web', group('vpc', { locked: true })), false);
    assert.equal(canNest(schema, 'web', group('vpc', { folded: true })), false);
    assert.equal(canNest(schema, 'db', null), false);
    assert.equal(canNest(schema, 'web', null), true);
});

test('the type list is searched by words, not by the description, and ranked by the label', () => {
    const types = [{ name: 'a', label: 'Web server', description: 'Serves pages' }, { name: 'b', label: 'Server', search: ['ec2'] }, { name: 'c', label: 'Database', category: 'storage', categoryLabel: 'Storage' }];
    assert.deepEqual(searchTypes(types, 'server').map((t) => t.name), ['b', 'a']);
    assert.deepEqual(searchTypes(types, 'server\u0085').map((t) => t.name), ['b', 'a']);
    assert.deepEqual(searchTypes(types, 'ec2').map((t) => t.name), ['b']);
    assert.deepEqual(searchTypes(types, 'stor data').map((t) => t.name), ['c']);
    assert.deepEqual(searchTypes(types, 'pages').map((t) => t.name), []);
    assert.equal(searchTypes(types, ' ').length, 3);
});

test('the recent types come first in the order of use and the others keep their order', () => {
    const items = ['a', 'b', 'c', 'd'].map((name) => ({ type: { name } }));
    const ordered = recentFirst(items, ['c', 'missing', 'a', 'c']);
    assert.deepEqual(ordered.shown.map((x) => x.type.name), ['c', 'a', 'b', 'd']);
    assert.equal(ordered.recent, 2);
    assert.deepEqual(recentFirst(items, []), { shown: items, recent: 0 });
});

test('the type list is searched in capitals one letter at a time and split at the spaces of .NET', () => {
    const types = [{ name: 'street', label: 'ΟΔΟΣ' }, { name: 'size', label: 'GROẞ' }, { name: 'temperature', label: '\u212A' }, { name: 'server', label: 'Server' }, { name: 'road', label: 'Straße' }];
    assert.deepEqual(searchTypes(types, 'οδοσ').map((t) => t.name), ['street']);
    assert.deepEqual(searchTypes(types, 'groß').map((t) => t.name), []);
    assert.deepEqual(searchTypes(types, 'strasse').map((t) => t.name), []);
    assert.deepEqual(searchTypes(types, 'k').map((t) => t.name), []);
    assert.deepEqual(searchTypes(types, 'server\u0085').map((t) => t.name), ['server']);
    assert.deepEqual(searchTypes(types, '\uFEFFserver').map((t) => t.name), []);
});

test('keys are named with the modifiers in a fixed order', () => {
    const key = (k, extra = {}) => keyName({ key: k, code: '', ctrlKey: false, metaKey: false, altKey: false, shiftKey: false, ...extra }, false);
    assert.equal(key('z', { ctrlKey: true }), 'Ctrl+Z');
    assert.equal(key('Z', { ctrlKey: true, shiftKey: true }), 'Ctrl+Shift+Z');
    assert.equal(key('=', { ctrlKey: true }), 'Ctrl+Plus');
    assert.equal(key('+', { ctrlKey: true, shiftKey: true }), 'Ctrl+Plus');
    assert.equal(key('-', { ctrlKey: true }), 'Ctrl+Minus');
    assert.equal(key('F8', { shiftKey: true }), 'Shift+F8');
    assert.equal(key('Delete'), 'Delete');
    assert.equal(key('f', { ctrlKey: true, altKey: true, shiftKey: true, code: 'KeyF' }), 'Ctrl+Alt+Shift+F');
    assert.equal(key('Control', { ctrlKey: true }), null);
    assert.equal(keyName({ key: 'c', code: 'KeyC', ctrlKey: false, metaKey: true, altKey: false, shiftKey: false }, true), 'Ctrl+C');
    assert.equal(key('ä', { ctrlKey: true }), 'Ctrl+Ä');
    assert.equal(key('Ä', { ctrlKey: true, shiftKey: true }), 'Ctrl+Shift+Ä');
    assert.equal(key('Ж', { ctrlKey: true, shiftKey: true }), 'Ctrl+Shift+Ж');
    assert.equal(key('!', { ctrlKey: true, shiftKey: true }), 'Ctrl+!');
    assert.equal(key('ß', { ctrlKey: true }), 'Ctrl+ß');
    assert.equal(key('\u0131', { ctrlKey: true }), 'Ctrl+I');
});

test('with Alt, a letter or a digit is the key pressed and Shift is written', () => {
    const key = (k, extra = {}) => keyName({ key: k, code: '', ctrlKey: false, metaKey: false, altKey: false, shiftKey: false, ...extra }, false);
    assert.equal(key('1', { altKey: true, code: 'Digit1' }), 'Alt+1');
    assert.equal(key('!', { altKey: true, shiftKey: true, code: 'Digit1' }), 'Alt+Shift+1');
    assert.equal(key('å', { altKey: true, code: 'KeyA' }), 'Alt+A');
});

test('key names of commands match in any case', () => {
    const pressed = keyName({ key: 'Pause', code: 'Pause', ctrlKey: true, metaKey: false, altKey: false, shiftKey: false }, false);
    assert.equal(commandKey('Ctrl+pause'), commandKey(pressed));
    const sharp = keyName({ key: 'ß', code: 'Minus', ctrlKey: true, metaKey: false, altKey: false, shiftKey: false }, false);
    assert.equal(commandKey('Ctrl+ß'), commandKey(sharp));
});

test('command zoom moves in steps on a 5% grid and passes 100%', () => {
    assert.equal(nextZoom(1, 1, 0.05, 8), 1.2);
    assert.equal(nextZoom(1.2, -1, 0.05, 8), 1);
    assert.equal(nextZoom(0.9, 1, 0.05, 8), 1);
    assert.equal(nextZoom(7.5, 1, 0.05, 8), 8);
    assert.equal(nextZoom(0.05, -1, 0.05, 8), 0.05);
    assert.equal(nextZoom(0.06, 1, 0.05, 8), 0.1);
    assert.equal(nextZoom(0.09, -1, 0.05, 8), 0.05);
    assert.equal(nextZoom(0.05, 1, 0.05, 8), 0.1);
    assert.equal(nextZoom(0.1, -1, 0.05, 8), 0.05);
});

test('quick add places the element beside the connection point', () => {
    const origin = { x: 100, y: 100, w: 100, h: 50 };
    assert.deepEqual(placeBeside(origin, 'right', { w: 40, h: 20 }, 80), { x: 280, y: 115, w: 40, h: 20 });
    assert.deepEqual(placeBeside(origin, 'top', { w: 40, h: 20 }, 80, 130), { x: 110, y: 0, w: 40, h: 20 });
});

test('reverting keeps the values that changed after the commit', () => {
    const moved = fakeElement([['transform', 'translate(50,0)']]);
    const rendered = fakeElement([['transform', 'translate(80,0)']]);
    const saved = new Map([[moved, new Map([['transform', 'translate(0,0)']])], [rendered, new Map([['transform', 'translate(0,0)']])]]);
    const written = new Map([[moved, new Map([['transform', 'translate(50,0)']])], [rendered, new Map([['transform', 'translate(50,0)']])]]);

    restore(saved, written);

    assert.equal(moved.getAttribute('transform'), 'translate(0,0)');
    assert.equal(rendered.getAttribute('transform'), 'translate(80,0)');
});

test('a commit writes over the entry as it is when the pointer is released', () => {
    const table = new Map([['a', { id: 'a', x: 50, y: 0, w: 10, h: 10, locked: true }]]);

    const previous = applyEntry(table, 'a', { w: 20, h: 30 });

    assert.deepEqual(table.get('a'), { id: 'a', x: 50, y: 0, w: 20, h: 30, locked: true });
    assert.deepEqual(previous.get('a'), { id: 'a', x: 50, y: 0, w: 10, h: 10, locked: true });
    assert.equal(applyEntry(table, 'gone', { w: 1 }), null);
    assert.equal(table.has('gone'), false);
});

test('an element that a render changed is not restored in part', () => {
    const label = fakeElement([['data-label', 'Bar']]);
    const saved = new Map([[label, new Map([['data-label', 'Untitled'], ['data-default', '']])]]);
    const written = new Map([[label, new Map([['data-label', 'Foo'], ['data-default', null]])]]);

    restore(saved, written);

    assert.equal(label.getAttribute('data-label'), 'Bar');
    assert.equal(label.getAttribute('data-default'), null);
});

test('a commit still waiting keeps what it wrote over an older render, and goes back to that render', () => {
    const label = fakeElement([['data-label', 'Bar']]);
    const moved = fakeElement([['transform', 'translate(50,0)']]);
    const node = { nodeValue: 'Rendered' };
    const entry = {
        saved: new Map([[label, new Map([['data-label', 'Untitled'], ['data-default', '']])], [moved, new Map([['transform', 'translate(0,0)']])]]),
        written: new Map([[label, new Map([['data-label', 'Foo'], ['data-default', null]])], [moved, new Map([['transform', 'translate(50,0)']])]]),
        texts: [[node, 'Old']],
        writtenTexts: new Map([[node, 'New']]),
    };

    keepWritten(entry, new Set());
    const kept = [label.getAttribute('data-label'), label.getAttribute('data-default'), moved.getAttribute('transform'), node.nodeValue];
    restore(entry.saved, entry.written);

    assert.deepEqual(kept, ['Foo', null, 'translate(50,0)', 'New']);
    assert.deepEqual([label.getAttribute('data-label'), label.getAttribute('data-default'), moved.getAttribute('transform')], ['Bar', null, 'translate(0,0)']);
    assert.equal(entry.texts[0][1], 'Rendered');
});

test('a drag that started on a rejected commit goes back to where that commit started', () => {
    const moved = fakeElement([['transform', 'translate(80,0)']]);
    const rendered = fakeElement([['transform', 'translate(80,0)']]);
    const first = {
        saved: new Map([[moved, new Map([['transform', 'translate(0,0)']])], [rendered, new Map([['transform', 'translate(0,0)']])]]),
        written: new Map([[moved, new Map([['transform', 'translate(20,0)']])], [rendered, new Map([['transform', 'translate(20,0)']])]]),
    };
    const second = {
        saved: new Map([[moved, new Map([['transform', 'translate(20,0)']])]]),
        written: new Map([[moved, new Map([['transform', 'translate(50,0)']])]]),
    };
    const drag = new Map([[moved, new Map([['transform', 'translate(50,0)']])], [rendered, new Map([['transform', 'translate(30,0)']])]]);

    revertSaved(drag, second);
    revertSaved(drag, first);

    assert.equal(drag.get(moved).get('transform'), 'translate(0,0)');
    assert.equal(drag.get(rendered).get('transform'), 'translate(30,0)');
});

test('the first write of a drag keeps a render that arrived before it', () => {
    const element = fakeElement([['transform', 'translate(9,9)']]);
    const saved = new Map([[element, new Map([['transform', 'translate(0,0)']])]]);
    const written = new Map();

    writeAttribute(written, element, 'transform', 'translate(5,5)', saved);
    restore(saved, written);

    assert.equal(element.getAttribute('transform'), 'translate(9,9)');
});

test('a drag remembers what it wrote so that a cancel keeps a newer render', () => {
    const drawn = fakeElement([['d', 'M0 0']]);
    const rendered = fakeElement([['d', 'M0 0']]);
    const saved = new Map([[drawn, new Map([['d', 'M0 0']])], [rendered, new Map([['d', 'M0 0']])]]);
    const written = new Map();
    writeAttribute(written, drawn, 'd', 'M5 5', saved);
    writeAttribute(written, rendered, 'd', 'M5 5', saved);
    rendered.setAttribute('d', 'M9 9');

    restore(saved, written);

    assert.equal(drawn.getAttribute('d'), 'M0 0');
    assert.equal(rendered.getAttribute('d'), 'M9 9');
});

test('a render that arrives during a drag is what a cancel goes back to', () => {
    const element = fakeElement([['d', 'M0 0']]);
    const saved = new Map([[element, new Map([['d', 'M0 0']])]]);
    const written = new Map();
    writeAttribute(written, element, 'd', 'M5 5', saved);
    element.setAttribute('d', 'M9 9');
    writeAttribute(written, element, 'd', 'M6 6', saved);

    restore(saved, written);

    assert.equal(element.getAttribute('d'), 'M9 9');
});

test('a cancel leaves alone what the drag has not written', () => {
    const element = fakeElement([['d', 'M0 0']]);
    const saved = new Map([[element, new Map([['d', 'M0 0']])]]);
    element.setAttribute('d', 'M9 9');

    restore(saved, new Map());

    assert.equal(element.getAttribute('d'), 'M9 9');
});

test('a key with the Control key of a Mac or the Windows key has no name', () => {
    const base = { key: 'v', code: 'KeyV', ctrlKey: false, metaKey: false, altKey: false, shiftKey: false };
    assert.equal(keyName({ ...base, ctrlKey: true }, true), null);
    assert.equal(keyName({ ...base, metaKey: true }, false), null);
    assert.equal(keyName({ ...base, metaKey: true }, true), 'Ctrl+V');
});

test('a commit still waiting leaves alone what the current drag has written', () => {
    const element = fakeElement([['transform', 'translate(80,0)']]);
    const entry = {
        sent: false,
        version: null,
        saved: new Map([[element, new Map([['transform', 'translate(0,0)']])]]),
        written: new Map([[element, new Map([['transform', 'translate(50,0)']])]]),
        writtenTexts: new Map(),
    };

    settleWritten([entry], new Map([[element, new Map([['transform', 'translate(80,0)']])]]));

    assert.equal(element.getAttribute('transform'), 'translate(80,0)');
    assert.equal(entry.saved.get(element).get('transform'), 'translate(0,0)');
});

test('a commit still waiting leaves alone what a later commit has written, so both go back to the start', () => {
    const element = fakeElement([['transform', 'translate(10,10)']]);
    const node = { nodeValue: 'Second' };
    const first = {
        sent: false,
        version: null,
        saved: new Map([[element, new Map([['transform', 'translate(0,0)']])]]),
        written: new Map([[element, new Map([['transform', 'translate(10,0)']])]]),
        texts: [[node, 'Start']],
        writtenTexts: new Map([[node, 'First']]),
    };
    const second = {
        sent: false,
        version: null,
        saved: new Map([[element, new Map([['transform', 'translate(10,0)']])]]),
        written: new Map([[element, new Map([['transform', 'translate(10,10)']])]]),
        texts: [[node, 'First']],
        writtenTexts: new Map([[node, 'Second']]),
    };

    settleWritten([first, second], null);
    const kept = [element.getAttribute('transform'), node.nodeValue];
    for (const item of [second, first]) {
        restore(item.saved, item.written);
        restoreTexts(item.texts, item.writtenTexts);
    }

    assert.deepEqual(kept, ['translate(10,10)', 'Second']);
    assert.deepEqual([element.getAttribute('transform'), node.nodeValue], ['translate(0,0)', 'Start']);
});

test('a text that a rendering changed after the commit wrote it is not put back', () => {
    const node = { nodeValue: 'Rendered' };

    restoreTexts([[node, 'Start']], new Map([[node, 'Typed']]));

    assert.equal(node.nodeValue, 'Rendered');
});

test('a commit waiting for its answer leaves its elements to the renderings, even over an earlier answered one', () => {
    const element = fakeElement([['transform', 'translate(5,0)']]);
    const entry = (version, before, after) => ({
        sent: true,
        version,
        saved: new Map([[element, new Map([['transform', before]])]]),
        written: new Map([[element, new Map([['transform', after]])]]),
        texts: [],
        writtenTexts: new Map(),
    });

    settleWritten([entry(1, 'translate(0,0)', 'translate(10,0)'), entry(null, 'translate(10,0)', 'translate(20,0)')], null);

    assert.equal(element.getAttribute('transform'), 'translate(5,0)');
});

test('the commits that stay write their values back after a later one is reverted', () => {
    const element = fakeElement([['transform', 'translate(20,0)']]);
    const entry = (sent, version, before, after) => ({
        sent,
        version,
        saved: new Map([[element, new Map([['transform', before]])]]),
        written: new Map([[element, new Map([['transform', after]])]]),
        texts: [],
        writtenTexts: new Map(),
    });
    const first = entry(true, 1, 'translate(0,0)', 'translate(10,0)');
    const second = entry(false, null, 'translate(10,0)', 'translate(20,0)');
    element.setAttribute('transform', 'translate(5,0)');

    settleWritten([first, second], null);
    const kept = element.getAttribute('transform');
    restore(second.saved, second.written);
    const restored = element.getAttribute('transform');
    settleWritten([first], null);

    assert.deepEqual([kept, restored, element.getAttribute('transform')], ['translate(20,0)', 'translate(5,0)', 'translate(10,0)']);
});

test('what the renderings left alone after an accepted commit goes back to the value before the drag', () => {
    const left = fakeElement([['transform', 'translate(0,0)']]);
    const rendered = fakeElement([['transform', 'translate(0,0)']]);
    const cleared = fakeElement([['transform', 'translate(0,0)']]);
    const hidden = fakeElement([]);
    const label = fakeElement([['data-label', 'Old']]);
    const saved = new Map([left, rendered, cleared, hidden].map((element) => [element, new Map([['transform', element.getAttribute('transform')]])]));
    const dragged = new Map();
    for (const element of saved.keys()) {
        writeAttribute(dragged, element, 'transform', 'translate(50,0)', saved);
    }
    const during = left.getAttribute('transform');
    cleared.removeAttribute('transform');
    saved.set(label, new Map([['data-label', 'Old'], ['data-default', null]]));
    label.setAttribute('data-label', 'New');

    const written = new Map([...saved].map(([element, values]) => [element, new Map([...values.keys()].map((attribute) => [attribute, markWritten(element, attribute)]))]));
    rendered.setAttribute('transform', 'translate(50,0)');
    restoreUnchanged({ saved, written }, []);

    assert.equal(during, 'translate(50,0)');
    assert.deepEqual([left, rendered, cleared, hidden].map((element) => element.getAttribute('transform')), ['translate(0,0)', 'translate(50,0)', null, null]);
    assert.deepEqual([label.getAttribute('data-label'), label.getAttribute('data-default')], ['New', null]);
});

test('a drag that starts before the answer of the last commit goes back to what that answer leaves', () => {
    const elements = ['M0 0', 'M0 0', 'M0 0'].map((value) => fakeElement([['d', value]]));
    const [left, rendered, early] = elements;
    const drag = (value) => {
        const state = { saved: new Map(elements.map((element) => [element, new Map([['d', element.getAttribute('d')]])])), written: new Map() };
        for (const element of elements) {
            writeAttribute(state.written, element, 'd', value, state.saved);
        }
        return state;
    };
    const first = drag('M5 5');
    first.written = new Map(elements.map((element) => [element, new Map([['d', markWritten(element, 'd')]])]));
    const again = markWritten(left, 'd');
    early.setAttribute('d', 'M5 5');
    const second = drag('M9 9');
    rendered.setAttribute('d', 'M9 9');

    restoreUnchanged(first, [second.saved, new Map()]);
    for (const element of elements) {
        writeAttribute(second.written, element, 'd', 'M9 9', second.saved);
    }
    const written = elements.map((element) => element.getAttribute('d').trim());
    restore(second.saved, second.written);

    assert.equal(again, first.written.get(left).get('d'));
    assert.deepEqual(written, ['M9 9', 'M9 9', 'M9 9']);
    assert.deepEqual(elements.map((element) => element.getAttribute('d')), ['M0 0', 'M9 9', 'M5 5']);
});

test('a selection that the view already has is not sent again', () => {
    const sent = new Set(['a', 'b']);
    assert.equal(changedSelection(new Set(['b', 'a']), sent), null);
    assert.deepEqual(changedSelection(['a'], sent), ['a']);
    assert.deepEqual(changedSelection(['a', 'b', 'c'], sent), ['a', 'b', 'c']);
    assert.deepEqual(changedSelection(new Set(['a', 'b']), null), ['a', 'b']);
});

test('a list scrolls just enough to show the active row', () => {
    assert.equal(scrollToShow(0, 100, 40, 20), 0);
    assert.equal(scrollToShow(0, 100, 120, 20), 40);
    assert.equal(scrollToShow(80, 100, 40, 20), 40);
});

test('an id finds its first element, the same as a query of the element', () => {
    const element = (id) => ({ dataset: { id } });
    const first = element('a');
    const other = element('b');
    assert.deepEqual([...firstById([first, other, element('a')], 'id')], [['a', first], ['b', other]]);
});

test('a canvas that draws the probe pixel can hold the image', () => {
    const pixels = new Map();
    const context = {
        fillStyle: '',
        fillRect(x, y) { pixels.set(`${x},${y}`, this.fillStyle); },
        clearRect(x, y) { pixels.delete(`${x},${y}`); },
        getImageData(x, y) { return { data: pixels.get(`${x},${y}`) === '#010203' ? [1, 2, 3, 255] : [0, 0, 0, 0] }; },
    };
    assert.equal(canDrawAt(context, 99, 49), true);
    assert.equal(pixels.size, 0);
});

test('a canvas beyond the limits of the browser is too large, whether the probe pixel stays empty or reading it throws', () => {
    const context = (getImageData) => ({ fillStyle: '', fillRect() { }, clearRect() { }, getImageData });
    assert.equal(canDrawAt(context(() => ({ data: [0, 0, 0, 0] })), 70000, 0), false);
    assert.equal(canDrawAt(context(() => { throw new Error('NS_ERROR_FAILURE'); }), 70000, 0), false);
});

test('an image whose address answers with a page is left out and reported with the elements that show it', async (t) => {
    globalThis.document = { baseURI: 'http://localhost/app/' };
    t.after(() => delete globalThis.document);
    const removed = [];
    const images = [['a', 'image'], ['b', 'untyped'], ['c', 'page'], ['d', 'page'], ['e', 'gone']].map(([id, href]) => ({
        ...fakeElement([['href', href]]),
        closest: () => fakeElement([['data-id', id]]),
        remove() { removed.push(id); },
    }));
    const cache = new Map([
        ['http://localhost/app/image', 'data:image/png;base64,AA=='],
        ['http://localhost/app/untyped', 'data:application/octet-stream;base64,AA=='],
        ['http://localhost/app/page', 'data:text/html; charset=utf-8;base64,AA=='],
        ['http://localhost/app/gone', null],
    ]);
    assert.deepEqual(await embedImages({ querySelectorAll: () => images }, cache), [{ url: 'page', ids: ['c', 'd'] }, { url: 'gone', ids: ['e'] }]);
    assert.deepEqual(removed, ['c', 'd', 'e']);
    assert.equal(images[0].getAttribute('href'), 'data:image/png;base64,AA==');
    assert.equal(images[1].getAttribute('href'), 'data:application/octet-stream;base64,AA==');
});

test('a point along a route is measured from the end of its placement', () => {
    const route = [{ x: 0, y: 0 }, { x: 100, y: 0 }, { x: 100, y: 0 }, { x: 100, y: 50 }];
    assert.deepEqual(pointAlong(route, 'middle', 0), { x: 75, y: 0, tx: 1, ty: 0 });
    assert.deepEqual(pointAlong(route, 'source', 12), { x: 12, y: 0, tx: 1, ty: 0 });
    assert.deepEqual(pointAlong(route, 'target', 12), { x: 100, y: 38, tx: 0, ty: 1 });
    assert.deepEqual(pointAlong(route, 'source', 1000), { x: 100, y: 50, tx: 0, ty: 1 });
    assert.deepEqual(pointAlong(route, 'target', 1000), { x: 0, y: 0, tx: 1, ty: 0 });
    assert.deepEqual(pointAlong([{ x: 5, y: 5 }, { x: 5, y: 5 }], 'middle', 0), { x: 5, y: 5, tx: 0, ty: 0 });
    assert.deepEqual(pointAlong([], 'middle', 0), { x: 0, y: 0, tx: 0, ty: 0 });
});

test('a curve is measured on the curve, not on its control points', () => {
    const route = [{ x: 0, y: 0 }, { x: 50, y: 0 }, { x: 50, y: 100 }, { x: 100, y: 100 }];
    const line = linePoints(route, 'curved');
    assert.equal(line.length, 25);
    assert.deepEqual([line[0], line[24]], [route[0], route[3]]);
    const middle = pointAlong(line, 'middle', 0);
    assert.ok((Math.abs(middle.x - 50) < 1e-6) && (Math.abs(middle.y - 50) < 1e-6));
    assert.equal(linePoints(route, 'orthogonal'), route);
});

test('a label at an end sits past its point, away from that end', () => {
    const plain = (offset) => ({ x: offset.x + 0, y: offset.y + 0 });
    assert.deepEqual(plain(linkLabelOffset('source', null, 1, 0, 40, 14)), { x: 20, y: 0 });
    assert.deepEqual(plain(linkLabelOffset('target', null, 0, 1, 40, 14)), { x: 0, y: -7 });
    assert.deepEqual(plain(linkLabelOffset('source', null, 0.6, 0.8, 40, 20)), { x: 12, y: 16 });
    assert.deepEqual(plain(linkLabelOffset('middle', null, 1, 0, 40, 14)), { x: 0, y: 0 });
});

test('a label beside the line goes above a level stretch and right of an upright one', () => {
    const plain = (offset) => ({ x: offset.x + 0, y: offset.y + 0 });
    assert.deepEqual(plain(linkLabelOffset('middle', 'beside', 1, 0, 40, 14)), { x: 0, y: -9 });
    assert.deepEqual(plain(linkLabelOffset('middle', 'beside', -1, 0, 40, 14)), { x: 0, y: -9 });
    assert.deepEqual(plain(linkLabelOffset('middle', 'beside', 0, 1, 40, 14)), { x: 22, y: 0 });
    assert.deepEqual(plain(linkLabelOffset('middle', 'beside', 0, -1, 40, 14)), { x: 22, y: 0 });
    assert.deepEqual(plain(linkLabelOffset('source', 'beside', 1, 0, 40, 14)), { x: 20, y: -9 });
    assert.deepEqual(plain(linkLabelOffset('middle', 'beside', 0, 0, 40, 14)), { x: 0, y: 0 });
});

test('badges of a link follow the label on the line at the middle, or center there without one', () => {
    assert.equal(linkBadgeStart(40, 0), -20);
    assert.equal(linkBadgeStart(40, 30), 19);
});

test('a route comes back from the path of a link, and a dragged label finds its place along it', () => {
    assert.deepEqual(routePoints('M100,25L300,25'), [{ x: 100, y: 25 }, { x: 300, y: 25 }]);
    assert.equal(routePoints('M0,0C50,0 50,100 100,100').length, 4);
    assert.deepEqual(translateOf('translate(12.5,-3)'), { x: 12.5, y: -3 });
    assert.deepEqual(translateOf('translate(12.5,-3) '), { x: 12.5, y: -3 });
    assert.deepEqual(translateOf(null), { x: 0, y: 0 });
    const route = [{ x: 0, y: 0 }, { x: 100, y: 0 }, { x: 100, y: 50 }];
    assert.deepEqual(nearestAlong(route, 90, 20), { x: 100, y: 20, distance: 120, total: 150 });
    assert.deepEqual(nearestAlong(route, -10, -5), { x: 0, y: 0, distance: 0, total: 150 });
    assert.equal(labelAlong('middle', 120, 150), 0.8);
    assert.equal(labelAlong('source', 120, 150), 120);
    assert.equal(labelAlong('target', 120, 150), 30);
    assert.deepEqual(pointAlong(route, 'middle', 0, 0.8), { x: 100, y: 20, tx: 0, ty: 1 });
});

test('a rounded route comes back as points on the line before rounding', () => {
    const route = [{ x: 0, y: 0 }, { x: 100, y: 0 }, { x: 100, y: 50 }];
    const points = routePoints(toPath(route, 'orthogonal', 0, 0, 8));
    assert.deepEqual(points, [{ x: 0, y: 0 }, { x: 92, y: 0 }, { x: 100, y: 0 }, { x: 100, y: 8 }, { x: 100, y: 50 }]);
    assert.deepEqual(nearestAlong(points, 90, 20), nearestAlong(route, 90, 20));
    assert.deepEqual(pointAlong(points, 'middle', 0, 0.8), pointAlong(route, 'middle', 0, 0.8));
});

test('the menu keys are the context menu key and shift f10', () => {
    assert.equal(isMenuKey(keyName({ key: 'ContextMenu' }, false)), true);
    assert.equal(isMenuKey(keyName({ key: 'F10', shiftKey: true }, false)), true);
    assert.equal(isMenuKey(keyName({ key: 'F10', shiftKey: true }, true)), true);
    assert.equal(isMenuKey(keyName({ key: 'F10' }, false)), false);
    assert.equal(isMenuKey(keyName({ key: 'F10', shiftKey: true, ctrlKey: true }, false)), false);
    assert.equal(isMenuKey(null), false);
});

test('only inputs that take text, text areas and editable content are text fields', () => {
    const inside = (field) => ({ closest: () => field });
    const input = (type) => inside({ localName: 'input', type });
    for (const type of ['text', 'search', 'url', 'tel', 'email', 'password', 'number']) {
        assert.equal(isTextField(input(type)), true, type);
    }
    for (const type of ['checkbox', 'radio', 'range', 'date', 'time', 'datetime-local', 'month', 'week', 'color', 'file', 'button', 'submit', 'reset', 'image']) {
        assert.equal(isTextField(input(type)), false, type);
    }
    assert.equal(isTextField(inside({ localName: 'textarea' })), true);
    assert.equal(isTextField(inside({ localName: 'div' })), true);
    assert.equal(isTextField(inside(null)), false);
    assert.equal(isTextField(null), false);
});

test('the keys that scroll the page are the plain arrows, the page keys, home, end and space', () => {
    for (const key of ['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'PageUp', 'PageDown', 'Home', 'End', ' ']) {
        assert.equal(scrollsPage(keyName({ key }, false), false), true, key);
        assert.equal(scrollsPage(keyName({ key }, true), true), true, key);
    }
    assert.equal(scrollsPage(keyName({ key: 'Home', ctrlKey: true }, false), false), true);
    assert.equal(scrollsPage(keyName({ key: 'End', ctrlKey: true }, false), false), true);
    assert.equal(scrollsPage(keyName({ key: ' ', shiftKey: true }, false), false), true);
    for (const event of [{ key: 'ArrowLeft', altKey: true }, { key: 'ArrowRight', altKey: true }, { key: 'ArrowUp', altKey: true }, { key: 'ArrowUp', ctrlKey: true }, { key: 'ArrowLeft', shiftKey: true }, { key: 'PageDown', ctrlKey: true }, { key: 'Home', altKey: true }, { key: 'Tab' }, { key: 'a' }]) {
        assert.equal(scrollsPage(keyName(event, false), false), false, JSON.stringify(event));
    }
    assert.equal(scrollsPage(null, false), false);
});

test('on a mac option and command with up and down also scroll the page but command with left and right do not', () => {
    assert.equal(scrollsPage(keyName({ key: 'ArrowUp', altKey: true }, true), true), true);
    assert.equal(scrollsPage(keyName({ key: 'ArrowDown', altKey: true }, true), true), true);
    assert.equal(scrollsPage(keyName({ key: 'ArrowUp', metaKey: true }, true), true), true);
    assert.equal(scrollsPage(keyName({ key: 'ArrowDown', metaKey: true }, true), true), true);
    assert.equal(scrollsPage(keyName({ key: 'ArrowLeft', metaKey: true }, true), true), false);
    assert.equal(scrollsPage(keyName({ key: 'ArrowRight', metaKey: true }, true), true), false);
    assert.equal(scrollsPage(keyName({ key: 'ArrowUp', ctrlKey: true }, true), true), false);
    assert.equal(scrollsPage(null, true), false);
});

test('a rectangle on the screen follows the view and the gesture', () => {
    const bounds = { x: 10, y: 20, w: 30, h: 40 };
    const view = { x: 5, y: 6, zoom: 2 };
    assert.deepEqual(screenRect(bounds, view, null), { left: 25, top: 46, right: 85, bottom: 126 });
    assert.deepEqual(screenRect(bounds, view, { k: 1.5, x: 10, y: -4 }), { left: 47.5, top: 65, right: 137.5, bottom: 185 });
});

test('a rectangle is clipped to the view and is null outside it', () => {
    const size = { width: 800, height: 600 };
    assert.deepEqual(clipRect({ left: -20, top: 100, right: 50, bottom: 700 }, size), { left: 0, top: 100, right: 50, bottom: 600 });
    assert.equal(clipRect({ left: 810, top: 100, right: 900, bottom: 200 }, size), null);
    assert.equal(clipRect({ left: 100, top: -90, right: 200, bottom: -10 }, size), null);
});

test('the export area adds the margin on every side and never a negative one', () => {
    const box = { x: 10, y: -20, width: 300, height: 200 };
    assert.deepEqual(exportArea(box, 10), { x: 0, y: -30, width: 320, height: 220 });
    assert.deepEqual(exportArea(box, 0), box);
    assert.deepEqual(exportArea(box, -5), box);
});

test('a box is outside the area only when it is farther away than the reach on some side', () => {
    const area = { x: 100, y: 100, width: 200, height: 100 };
    assert.equal(isOutside({ x: 150, y: 120, width: 10, height: 10 }, area, 32), false);
    assert.equal(isOutside({ x: 58, y: 120, width: 10, height: 10 }, area, 32), false);
    assert.equal(isOutside({ x: 57, y: 120, width: 10, height: 10 }, area, 32), true);
    assert.equal(isOutside({ x: 332, y: 120, width: 10, height: 10 }, area, 32), false);
    assert.equal(isOutside({ x: 333, y: 120, width: 10, height: 10 }, area, 32), true);
    assert.equal(isOutside({ x: 150, y: 58, width: 10, height: 10 }, area, 32), false);
    assert.equal(isOutside({ x: 150, y: 57, width: 10, height: 10 }, area, 32), true);
    assert.equal(isOutside({ x: 150, y: 232, width: 10, height: 10 }, area, 32), false);
    assert.equal(isOutside({ x: 150, y: 233, width: 10, height: 10 }, area, 32), true);
    assert.equal(isOutside({ x: 0, y: 0, width: 400, height: 300 }, area, 0), false);
});

test('hex and rgb colors are read with their alpha', () => {
    assert.deepEqual(parseColor('#ABC'), { r: 170, g: 187, b: 204, a: 1 });
    assert.deepEqual(parseColor('#11223380'), { r: 17, g: 34, b: 51, a: 128 / 255 });
    assert.deepEqual(parseColor('rgb(31, 35, 40)'), { r: 31, g: 35, b: 40, a: 1 });
    assert.deepEqual(parseColor('rgba(10, 20, 30, 0.5)'), { r: 10, g: 20, b: 30, a: 0.5 });
    assert.deepEqual(parseColor('rgb(10 20 30 / 25%)'), { r: 10, g: 20, b: 30, a: 0.25 });
    assert.deepEqual(parseColor('rgb(300, -5, 0)'), { r: 255, g: 0, b: 0, a: 1 });
    assert.deepEqual(parseColor(' Transparent '), { r: 0, g: 0, b: 0, a: 0 });
});

test('colors that are not hex or rgb are left to the browser', () => {
    for (const value of ['oklch(0.5 0.1 200)', 'color(srgb 1 0 0)', 'red', '#12345', 'rgb(1, 2)', 'rgb(a, b, c)', '']) {
        assert.equal(parseColor(value), null, value);
    }
});

test('a hex color rounds and limits its channels', () => {
    assert.equal(hexColor({ r: 255.4, g: -3, b: 127.5 }), '#FF0080');
});

test('an exported paint is a hex color with its alpha as the opacity', () => {
    const read = (value) => parseColor(value) ?? (value.startsWith('oklch(') ? { r: 31.4, g: 120, b: 255, a: 0.12 } : null);
    assert.deepEqual(exportPaint('rgb(31, 35, 40)', '', read), { value: '#1F2328', opacity: 1 });
    assert.deepEqual(exportPaint('oklch(0.58 0.16 255 / 0.12)', '', read), { value: '#1F78FF', opacity: 0.12 });
    assert.deepEqual(exportPaint('currentcolor', 'rgba(255, 0, 0, 0.5)', read), { value: '#FF0000', opacity: 0.5 });
    assert.deepEqual(exportPaint('rgba(0, 0, 0, 0)', '', read), { value: 'none', opacity: 1 });
});

test('paints that are not colors are exported as they are', () => {
    const read = () => {
        throw new Error('The paint was read as a color.');
    };
    for (const value of ['none', 'url(#arrow)', 'context-stroke', '']) {
        assert.deepEqual(exportPaint(value, '', read), { value, opacity: 1 });
    }
    assert.deepEqual(exportPaint('unknown(1)', '', () => null), { value: 'unknown(1)', opacity: 1 });
});

test('an exported opacity keeps three decimals', () => {
    assert.equal(exportOpacity(1), '1');
    assert.equal(exportOpacity(0.12 * 0.5), '0.06');
    assert.equal(exportOpacity(31 / 255), '0.122');
});

test('path data reads implicit commands relative points and exponents', () => {
    assert.deepEqual(pathSegments('m10 20 5 5h3v-2z'), [
        { type: 'M', values: [10, 20] },
        { type: 'L', values: [15, 25] },
        { type: 'L', values: [18, 25] },
        { type: 'L', values: [18, 23] },
        { type: 'Z', values: [] },
    ]);
    assert.deepEqual(pathSegments('M10 20L15 25Zl1 1'), [
        { type: 'M', values: [10, 20] },
        { type: 'L', values: [15, 25] },
        { type: 'Z', values: [] },
        { type: 'L', values: [11, 21] },
    ]);
    assert.deepEqual(pathSegments('M1e2-1.5e-1.5.5'), [
        { type: 'M', values: [100, -0.15] },
        { type: 'L', values: [0.5, 0.5] },
    ]);
});

test('arc flags may be written without separators', () => {
    assert.deepEqual(pathSegments('M0 0A5 5 0 1110 0'), [
        { type: 'M', values: [0, 0] },
        { type: 'A', values: [5, 5, 0, 1, 1, 10, 0] },
    ]);
    assert.deepEqual(pathSegments('M0 0a-5-5 30 0 0 10 0'), [
        { type: 'M', values: [0, 0] },
        { type: 'A', values: [5, 5, 30, 0, 0, 10, 0] },
    ]);
});

test('smooth curves reflect the control point of the curve before them', () => {
    assert.deepEqual(pathSegments('M0 0C10 0 20 10 30 10S50 20 60 20'), [
        { type: 'M', values: [0, 0] },
        { type: 'C', values: [10, 0, 20, 10, 30, 10] },
        { type: 'C', values: [40, 10, 50, 20, 60, 20] },
    ]);
    assert.deepEqual(pathSegments('M0 0Q10 10 20 0T40 0'), [
        { type: 'M', values: [0, 0] },
        { type: 'Q', values: [10, 10, 20, 0] },
        { type: 'Q', values: [30, -10, 40, 0] },
    ]);
    assert.deepEqual(pathSegments('M0 0S10 10 20 0').at(-1), { type: 'C', values: [0, 0, 10, 10, 20, 0] });
});

test('a path stops at the first value it cannot read', () => {
    assert.deepEqual(pathSegments('M0 0L10 10L5'), [
        { type: 'M', values: [0, 0] },
        { type: 'L', values: [10, 10] },
    ]);
    assert.deepEqual(pathSegments('M0 0A5 5 0 2 0 10 0'), [{ type: 'M', values: [0, 0] }]);
    assert.deepEqual(pathSegments('10 10'), []);
});

test('a path shape takes the scale of its box into its points', () => {
    assert.equal(transformPath('M0.25,0 L0.75,0 L1,0.5 L0.75,1 L0.25,1 L0,0.5 Z', { a: 120, b: 0, c: 0, d: 80, e: 0, f: 0 }), 'M30,0L90,0L120,40L90,80L30,80L0,40Z');
    assert.equal(transformPath('M0 0C0 1 1 1 1 0Q0.5 0.5 0 0', { a: 10, b: 0, c: 0, d: 20, e: 5, f: 5 }), 'M5,5C5,25 15,25 15,5Q10,15 5,5');
});

test('an arc keeps its shape under a scale a turn and a mirror', () => {
    assert.equal(transformPath('M0 0.5A0.5 0.5 0 0 1 1 0.5', { a: 120, b: 0, c: 0, d: 80, e: 0, f: 0 }), 'M0,40A60,40 0 0 1 120,40');
    assert.equal(transformPath('M0 0a1 1 45 0 1 1 1', { a: 3, b: 0, c: 0, d: 1, e: 0, f: 0 }), 'M0,0A3,1 0 0 1 3,1');
    assert.equal(transformPath('M0 0A2 1 0 1 0 4 0', { a: 0, b: 1, c: -1, d: 0, e: 0, f: 0 }), 'M0,0A2,1 90 1 0 0,4');
    assert.equal(transformPath('M0 0A2 1 30 0 1 1 1', { a: -1, b: 0, c: 0, d: 1, e: 10, f: 0 }), 'M10,0A2,1 150 0 0 9,1');
});

test('an arc that ends where it starts is left out', () => {
    assert.equal(transformPath('M1 1A5 5 0 0 1 1 1L2 2', { a: 2, b: 0, c: 0, d: 2, e: 0, f: 0 }), 'M2,2L4,4');
});

test('the selection bar sits 32 pixels above the middle of the selection', () => {
    const size = { width: 800, height: 600 };
    assert.deepEqual(barPlacement({ left: 100, top: 200, right: 200, bottom: 260 }, 80, 30, size), { left: 110, top: 138 });
});

test('the selection bar goes below the selection when there is no room above', () => {
    const size = { width: 800, height: 600 };
    assert.deepEqual(barPlacement({ left: 100, top: 40, right: 200, bottom: 100 }, 80, 30, size), { left: 110, top: 132 });
    assert.deepEqual(barPlacement({ left: 100, top: 20, right: 200, bottom: 590 }, 80, 30, size), { left: 110, top: 8 });
});

test('the selection bar is pushed inside the view from the sides', () => {
    const size = { width: 800, height: 600 };
    assert.deepEqual(barPlacement({ left: -50, top: 200, right: 10, bottom: 260 }, 80, 30, size), { left: 8, top: 138 });
    assert.deepEqual(barPlacement({ left: 780, top: 200, right: 820, bottom: 260 }, 80, 30, size), { left: 712, top: 138 });
    assert.deepEqual(barPlacement({ left: 100, top: 200, right: 200, bottom: 260 }, 900, 30, size), { left: 8, top: 138 });
});

test('the nearest point of a frame is on the closest side', () => {
    const frame = { x: 0, y: 0, w: 400, h: 200 };
    assert.deepEqual(nearestOnFrame(frame, { x: 200, y: 30 }), { side: 'top', ratio: 0.5, x: 200, y: 0, distance: 30 });
    assert.deepEqual(nearestOnFrame(frame, { x: 390, y: 60 }), { side: 'right', ratio: 0.3, x: 400, y: 60, distance: 10 });
    assert.deepEqual(nearestOnFrame(frame, { x: 100, y: 230 }), { side: 'bottom', ratio: 0.25, x: 100, y: 200, distance: 30 });
    assert.deepEqual(nearestOnFrame(frame, { x: -50, y: 250 }), { side: 'bottom', ratio: 0, x: 0, y: 200, distance: Math.hypot(50, 50) });
});

test('a straight link through the corner of a plain rectangle stops there', () => {
    const size = { w: 54.05, h: 54.21 };
    const points = routeLink({ form: 'straight' }, { x: 0, y: 0, ...size }, { x: 124.31499999999998, y: 124.68299999999999, ...size });
    assert.equal(toPath(points, 'straight'), 'M54.05,54.21L124.31,124.68');
});

test('a preview keeps the proportions of the default size inside 18 by 12', () => {
    assert.deepEqual(previewBox(32, 32), { x: 6, y: 6, w: 12, h: 12 });
    assert.deepEqual(previewBox(120, 80), { x: 3, y: 6, w: 18, h: 12 });
    assert.deepEqual(previewBox(120, 60), { x: 3, y: 7.5, w: 18, h: 9 });
    assert.deepEqual(previewBox(40, 120), { x: 10, y: 6, w: 4, h: 12 });
    assert.deepEqual(previewBox(800, 8), { x: 3, y: 11, w: 18, h: 2 });
    assert.deepEqual(previewBox(0, 60), { x: 3, y: 6, w: 18, h: 12 });
});

test('a preview shrinks the corner radius with the box', () => {
    assert.equal(previewRadius(10, 120, 60), 1.5);
    assert.equal(previewRadius(10, 40, 120), 1);
    assert.equal(previewRadius(100, 120, 60), 4.5);
    assert.equal(previewRadius(undefined, 120, 60), 0);
});

test('an attachment point is on its side at its ratio', () => {
    const frame = { x: 10, y: 20, w: 400, h: 200 };
    assert.deepEqual(attachmentPoint(frame, 'top', 0.25), { x: 110, y: 20 });
    assert.deepEqual(attachmentPoint(frame, 'right', 0.5), { x: 410, y: 120 });
    assert.deepEqual(attachmentPoint(frame, 'bottom', 1), { x: 410, y: 220 });
    assert.deepEqual(attachmentPoint(frame, 'left', 0), { x: 10, y: 20 });
});

test('the inner bounds of a group leave out the attached children', () => {
    const vpc = { ...box('vpc', 0, 0), kind: 'group', w: 400, h: 200 };
    const gw = { ...box('gw', 180, -20), w: 40, h: 40, parent: 'vpc', attachment: { side: 'top', ratio: 0.5 } };
    const table = new DiagramTable({ version: 1, boxes: [vpc, { ...box('a', 40, 80), parent: 'vpc' }, gw], links: [] });
    const alone = new DiagramTable({ version: 1, boxes: [vpc, gw], links: [] });
    assert.deepEqual(table.innerBounds('vpc', [20, 40, 20, 20]), { left: 20, top: 40, right: 160, bottom: 150 });
    assert.equal(alone.innerBounds('vpc', [20, 40, 20, 20]), null);
});

test('the minimap covers the diagram together with the visible area', () => {
    const extent = { left: 0, top: 10, right: 400, bottom: 210 };
    const empty = { left: Infinity, top: Infinity, right: -Infinity, bottom: -Infinity };
    assert.deepEqual(minimapBounds(extent, { x: 100, y: 50, w: 100, h: 50 }), { x: 0, y: 10, w: 400, h: 200 });
    assert.deepEqual(minimapBounds(extent, { x: -50, y: 100, w: 200, h: 300 }), { x: -50, y: 10, w: 450, h: 390 });
    assert.deepEqual(minimapBounds(empty, { x: 5, y: 6, w: 70, h: 80 }), { x: 5, y: 6, w: 70, h: 80 });
});

test('the minimap keeps the proportions and centers what it covers', () => {
    assert.deepEqual(fitMinimap({ x: 0, y: 0, w: 400, h: 200 }, 208, 208), { zoom: 0.5, x: 4, y: 54 });
    assert.deepEqual(fitMinimap({ x: 0, y: 0, w: 200, h: 400 }, 208, 208), { zoom: 0.5, x: 54, y: 4 });
    assert.deepEqual(fitMinimap({ x: -100, y: 40, w: 400, h: 800 }, 108, 208), { zoom: 0.25, x: 29, y: -6 });
    assert.equal(fitMinimap({ x: 0, y: 0, w: 400, h: 200 }, 8, 208), null);
    assert.equal(fitMinimap({ x: 0, y: 0, w: 0, h: 0 }, 208, 208), null);
});

test('a box on the minimap takes the colors of the theme where it has none of its own', () => {
    const theme = { fill: 'gray', stroke: 'black' };
    assert.deepEqual(minimapPaint({ fill: 'red', stroke: 'blue' }, theme), { fill: 'red', stroke: 'blue' });
    assert.deepEqual(minimapPaint({ fill: undefined, stroke: undefined }, theme), { fill: 'gray', stroke: 'black' });
    assert.deepEqual(minimapPaint({ fill: null, stroke: null }, theme), { fill: 'gray', stroke: null });
});

test('the view during a gesture is the view before it with the gesture applied', () => {
    const view = { zoom: 2, x: 10, y: 20 };
    assert.equal(composeView(view, null), view);
    assert.deepEqual(composeView(view, { k: 1.5, x: 4, y: -6 }), { zoom: 3, x: 19, y: 24 });
});

test('a typed character is one character without a command modifier', () => {
    const key = (name, modifiers = {}) => ({ key: name, ctrlKey: false, metaKey: false, altKey: false, ...modifiers, getModifierState: (state) => (state === 'AltGraph') && Boolean(modifiers.altGraph) });
    const face = String.fromCodePoint(0x1F600);
    assert.equal(typedCharacter(key('a'), false), 'a');
    assert.equal(typedCharacter(key(face), false), face);
    assert.equal(typedCharacter(key(' '), false), ' ');
    assert.equal(typedCharacter(key('Enter'), false), null);
    assert.equal(typedCharacter(key('a', { ctrlKey: true }), false), null);
    assert.equal(typedCharacter(key('a', { metaKey: true }), true), null);
    assert.equal(typedCharacter(key('b', { altKey: true }), false), null);
    assert.equal(typedCharacter(key('b', { altKey: true }), true), 'b');
    assert.equal(typedCharacter(key('e', { ctrlKey: true, altKey: true, altGraph: true }), false), 'e');
});

test('typing starts, waits or stays off as the text command allows', () => {
    assert.equal(typingState(undefined, false, false), null);
    assert.equal(typingState({ enabled: false, appCanExecute: false }, false, false), 'start');
    assert.equal(typingState({ enabled: true, appCanExecute: false }, true, false), 'start');
    assert.equal(typingState({ enabled: true, appCanExecute: false }, false, true), 'wait');
    assert.equal(typingState({ enabled: true, appCanExecute: true }, false, false), 'start');
    assert.equal(typingState({ enabled: false, appCanExecute: true }, false, false), null);
    assert.equal(typingState({ enabled: false, appCanExecute: true }, true, false), 'wait');
    assert.equal(typingState({ enabled: true, appCanExecute: true }, true, false), 'wait');
});

test('an image dropped while it is built is not kept', async () => {
    const controller = Object.create(DiagramController.prototype);
    controller.exports = new Map();
    controller.buildExport = async () => ({ blob: new Blob(['image']) });

    const kept = controller.exportDiagram({ number: 1 });
    const dropped = controller.exportDiagram({ number: 2 });
    controller.dropExport(2);
    await Promise.all([kept, dropped]);

    assert.equal(controller.takeExport(2).size, 0);
    assert.equal(controller.takeExport(1).size, 5);
    assert.equal(controller.takeExport(1).size, 0);
    assert.equal(controller.exports.size, 0);
});

test('the place tool stays only when it is locked or placed with the command key', () => {
    const keys = { shift: true, ctrl: false, alt: true, meta: false };
    assert.ok(!keepsTool(false, keys, false));
    assert.ok(keepsTool(true, keys, false));
    assert.ok(keepsTool(false, { ...keys, ctrl: true }, false));
    assert.ok(!keepsTool(false, { ...keys, ctrl: true }, true));
    assert.ok(keepsTool(false, { ...keys, meta: true }, true));
    assert.ok(!keepsTool(false, { ...keys, meta: true }, false));
});

test('options sent before the view heard of the tool keep the tool of the script', () => {
    const current = { tool: 'select', placingType: 'queue', placingItem: null, toolNumber: 1, dropEnabled: false };
    const late = { tool: 'place', placingType: 'server', placingItem: null, toolNumber: 1, dropEnabled: true };
    assert.deepEqual(currentTool(late, current, 2), { tool: 'select', placingType: 'queue', placingItem: null, toolNumber: 1, dropEnabled: true });
    assert.equal(currentTool(late, current, 1), late);
});

function placingController(options = {}) {
    const calls = [];
    const classes = new Set();
    const controller = Object.create(DiagramController.prototype);
    Object.assign(controller, {
        calls,
        classes,
        options: { tool: 'select', placingType: null, dropEnabled: true, toolLocked: false, ...options },
        schema: { types: new Map([['server', { name: 'server', w: 100, h: 50 }], ['queue', { name: 'queue', w: 100, h: 50 }], ['zone', { name: 'zone', overlay: true }]]) },
        table: { version: 5 },
        root: {
            classList: { add: (name) => classes.add(name), remove: (name) => classes.delete(name) },
            getBoundingClientRect: () => ({ left: 10, top: 20 }),
        },
        size: { width: 400, height: 300 },
        dotnet: { invokeMethodAsync: async (...args) => calls.push(args) },
        toolNumber: 0,
        placing: null,
        placed: false,
        external: null,
        waiting: false,
        mac: false,
        track: (promise) => promise,
        answered: (promise) => promise,
        finishEdit() { calls.push(['finishEdit']); },
        closePicker() { },
        endLinking() { },
        clearHover() { },
        placeSelectionBar() { },
        requestFrame() { calls.push(['frame']); },
        focusRoot() { calls.push(['focus']); },
        watchDrawn(state) { state.watcher = { disconnect() { calls.push(['disconnect']); } }; },
        updateExternal(placing) { placing.bounds = { x: 0, y: 0, w: 1, h: 1 }; placing.allowed = placing.type.name !== 'queue'; calls.push(['update', placing.point]); },
        clearExternalMarks(placing) { placing.bounds = null; calls.push(['clear']); },
        commitExternal(drop) { calls.push(['commit', drop.type.name ?? drop.type.item.id, drop.inside, drop.startVersion]); return drop.allowed; },
    });
    return controller;
}

const named = (controller, name) => controller.calls.filter((call) => call[0] === name);
const pressAt = (keys = {}, touch = false) => ({ touch, keys: { shift: false, ctrl: false, alt: false, meta: false, ...keys } });

test('picking a palette item starts the place tool and picking it again ends it', () => {
    const controller = placingController();
    controller.pickPlacing('server');
    assert.equal(controller.placing.type.name, 'server');
    assert.ok(controller.classes.has('mussel-diagram-placing'));
    controller.pickPlacing('queue');
    assert.equal(controller.placing.type.name, 'queue');
    controller.pickPlacing('queue');
    assert.equal(controller.placing, null);
    assert.ok(!controller.classes.has('mussel-diagram-placing'));
    assert.deepEqual(named(controller, 'OnToolChangedAsync'), [['OnToolChangedAsync', true, 'server', null, 1], ['OnToolChangedAsync', true, 'queue', null, 2], ['OnToolChangedAsync', false, 'queue', null, 3]]);
    assert.equal(named(controller, 'focus').length, 3);
});

test('the place tool needs a known type that can be dropped and a view that takes drops', () => {
    for (const options of [{ tool: 'place', placingType: 'zone' }, { tool: 'place', placingType: 'other' }, { tool: 'place', placingType: null }, { tool: 'connect', placingType: 'server' }, { tool: 'place', placingType: 'server', dropEnabled: false }]) {
        const controller = placingController(options);
        controller.applyTool();
        assert.equal(controller.placing, null);
    }
    const controller = placingController({ dropEnabled: false });
    controller.pickPlacing('server');
    assert.equal(controller.options.tool, 'select');
});

test('placing returns to the select tool unless the tool is kept or nothing was placed', () => {
    const at = { clientX: 60, clientY: 70, altKey: false };
    const placed = placingController({ tool: 'place', placingType: 'server' });
    placed.applyTool();
    placed.table.version = 8;
    placed.place(at, pressAt());
    assert.deepEqual(named(placed, 'update'), [['update', { x: 50, y: 50 }]]);
    assert.deepEqual(named(placed, 'commit'), [['commit', 'server', true, 8]]);
    assert.equal(placed.options.tool, 'select');
    assert.equal(placed.placing, null);
    assert.ok(placed.placed);

    const locked = placingController({ tool: 'place', placingType: 'server', toolLocked: true });
    locked.applyTool();
    locked.place(at, pressAt());
    assert.equal(locked.options.tool, 'place');
    assert.ok(locked.placing.inside);
    locked.place(at, pressAt({}, true));
    assert.ok(!locked.placing.inside);

    const refused = placingController({ tool: 'place', placingType: 'queue' });
    refused.applyTool();
    refused.place(at, pressAt());
    assert.equal(refused.options.tool, 'place');
    assert.ok(!refused.placed);
});

function sizingController(t, options = {}, type = {}) {
    withGlobals(t, { cancelAnimationFrame() { }, requestAnimationFrame: () => 1 });
    const controller = placingController({ tool: 'place', placingType: 'server', resizeEnabled: true, snapToElements: false, snapToGrid: true, gridSize: 10, snapTolerance: 6, panEnabled: false, ...options });
    controller.schema.types.set('server', { name: 'server', w: 100, h: 50, resizable: true, ...type });
    const layer = () => ({ replaceChildren() { } });
    Object.assign(controller, {
        view: { x: 0, y: 0, zoom: 1 },
        touches: new Map(),
        layers: { guides: layer(), candidates: layer(), preview: layer() },
        frameRequest: 0,
        settleTimer: 0,
        drag: null,
        press: null,
        shown: [],
        hideReason() { },
        foldGesture() { },
        captureCover() { },
        aimLinking() { },
        updateHover() { },
        focusPressed() { },
        markSplit() { },
        clearMarks() { },
        concealPorts() { },
        drawSelection() { },
        setNotAllowed() { },
        snapLines: () => ({ x: [], y: [] }),
        frameNear: () => null,
        showPlacement(placing, at, splits) { placing.allowed = true; controller.shown.push([placing.bounds, at, splits]); },
        commitExternal(drop) { calls.push([drop.bounds, drop.inside, drop.startVersion]); return drop.allowed; },
    });
    const calls = [];
    controller.root.setPointerCapture = () => { };
    const at = (x, y, extra = {}) => ({ clientX: x + 10, clientY: y + 20, button: 0, pointerType: 'mouse', pointerId: 1, target: { closest: () => null }, preventDefault() { }, ...extra });
    controller.applyTool();
    return {
        controller,
        calls,
        down: (x, y, extra) => controller.onPointerDown(at(x, y, extra)),
        move: (x, y, extra) => { controller.onPointerMove(at(x, y, extra)); controller.renderDrag(); },
        up: (x, y, extra) => controller.onPointerUp(at(x, y, extra)),
    };
}

test('a drag with the place tool places the type with the dragged size', (t) => {
    for (const [toX, toY, bounds] of [
        [263, 188, { x: 100, y: 100, w: 160, h: 90 }],
        [42, 188, { x: 40, y: 100, w: 60, h: 90 }],
        [263, 31, { x: 100, y: 30, w: 160, h: 70 }],
        [42, 31, { x: 40, y: 30, w: 60, h: 70 }],
        [450, 188, { x: 100, y: 100, w: 350, h: 90 }],
    ]) {
        const { controller, calls, down, move, up } = sizingController(t);
        down(103, 98);
        move(150, 150);
        assert.equal(controller.drag.kind, 'place');
        controller.table.version = 8;
        up(toX, toY);
        assert.deepEqual(calls, [[bounds, true, 8]]);
        assert.deepEqual(controller.shown.at(-1), [bounds, { x: 103, y: 98 }, false]);
        assert.equal(controller.options.tool, 'select');
        assert.ok(controller.placed);
        assert.equal(controller.drag, null);
    }
});

test('a dragged size keeps the smallest size of the type and Alt leaves the grid', (t) => {
    const least = sizingController(t, {}, { minW: 80, minH: 40 });
    least.down(100, 100);
    least.move(120, 120);
    least.up(90, 92);
    assert.deepEqual(least.calls, [[{ x: 20, y: 60, w: 80, h: 40 }, true, 5]]);
    const plain = sizingController(t);
    plain.down(100, 100);
    plain.move(120, 120);
    plain.up(100, 101);
    assert.deepEqual(plain.calls, [[{ x: 100, y: 100, w: 10, h: 10 }, true, 5]]);
    const free = sizingController(t);
    free.down(103, 98);
    free.move(120, 120);
    free.up(171, 163, { altKey: true });
    assert.deepEqual(free.calls, [[{ x: 103, y: 98, w: 68, h: 65 }, true, 5]]);
});

test('both corners of a dragged size take the lines of the elements', (t) => {
    const { controller, calls, down, move, up } = sizingController(t, { snapToElements: true });
    controller.snapLines = () => ({ x: [{ value: 105 }, { value: 197 }], y: [{ value: 144 }] });
    down(103, 98);
    move(150, 120);
    assert.ok(controller.placing.snappedX);
    assert.ok(!controller.placing.snappedY);
    move(150, 147);
    assert.ok(controller.placing.snappedY);
    up(194, 147);
    assert.deepEqual(calls, [[{ x: 105, y: 100, w: 92, h: 44 }, true, 5]]);
    const other = sizingController(t, { snapToElements: true });
    other.controller.snapLines = controller.snapLines;
    other.down(130, 146);
    other.move(150, 180);
    assert.ok(!other.controller.placing.snappedX);
    assert.ok(other.controller.placing.snappedY);
    other.move(194, 180);
    assert.ok(other.controller.placing.snappedX);
});

test('the first corner of a dragged size stays where the drag began', (t) => {
    const { controller, calls, down, move, up } = sizingController(t, { snapToElements: true });
    controller.snapLines = () => ({ x: [{ value: 105 }], y: [] });
    down(103, 98);
    move(150, 150);
    controller.snapLines = () => ({ x: [{ value: 90 }], y: [{ value: 80 }] });
    controller.view.zoom = 0.1;
    controller.refreshPlacing();
    move(150, 150);
    controller.view.zoom = 1;
    controller.refreshPlacing();
    up(171, 163);
    assert.deepEqual(calls, [[{ x: 105, y: 100, w: 65, h: 60 }, true, 5]]);
});

test('a drag places the usual size where the size cannot change', (t) => {
    for (const { options, type, near } of [{ type: { resizable: false } }, { options: { resizeEnabled: false } }, { type: { attachable: true }, near: {} }]) {
        const { controller, down, move, up } = sizingController(t, options, type);
        controller.frameNear = () => near ?? null;
        down(103, 98);
        move(150, 150);
        assert.equal(controller.drag, null);
        up(150, 150);
        assert.deepEqual(named(controller, 'update').at(-1), ['update', { x: 150, y: 150 }]);
        assert.ok(controller.placed);
    }
    const free = sizingController(t, {}, { attachable: true });
    free.down(103, 98);
    free.move(150, 150);
    assert.equal(free.controller.drag.kind, 'place');
    const near = sizingController(t);
    near.controller.frameNear = () => ({});
    near.down(103, 98);
    near.move(150, 150);
    assert.equal(near.controller.drag.kind, 'place');
});

test('a dragged size leaves nothing of the preview before it', (t) => {
    const { controller, down, move } = sizingController(t, { snapToElements: true });
    controller.snapLines = () => ({ x: [{ value: 105 }], y: [] });
    Object.assign(controller.placing, { attach: { side: 'top', ratio: 0.5 }, lines: { x: [], y: [] } });
    down(103, 98);
    move(150, 160, { altKey: true });
    assert.equal(controller.placing.attach, null);
    assert.ok(controller.placing.alt);
    assert.deepEqual(controller.placing.point, { x: 150, y: 160 });
    move(150, 160);
    assert.ok(!controller.placing.alt);
    assert.equal(controller.placing.bounds.x, 105);
    controller.updateModifiers({ key: 'Alt', altKey: true, shiftKey: false });
    controller.renderDrag();
    assert.ok(controller.placing.alt);
    assert.equal(controller.placing.bounds.x, 103);
});

test('a dragged size looks for no link to splice into', () => {
    const controller = placingController();
    let looked = 0;
    Object.assign(controller, {
        schema: { types: new Map() },
        table: { boxes: new Map(), countOfType: () => 0 },
        boxAt: () => null,
        clearMarks() { },
        hideStickyReason() { },
        setNotAllowed() { },
        showReason() { },
        reasonText: () => '',
        markSplit(state, split) { state.split = split; },
        spliceAt: () => { looked++; return { linkId: 'link' }; },
        drawGuides() { },
        drawExternalPreview() { },
    });
    const placing = { type: { name: 'server', w: 100, h: 50, topLevel: true }, bounds: { x: 0, y: 0, w: 1, h: 1 } };
    controller.showPlacement(placing, { x: 0, y: 0 }, false);
    assert.ok(placing.allowed);
    assert.equal(placing.split, null);
    assert.equal(looked, 0);
    controller.showPlacement(placing, { x: 0, y: 0 }, true);
    assert.equal(placing.split.linkId, 'link');
});

test('a finger pans with the place tool', (t) => {
    const { controller, calls, down, move, up } = sizingController(t);
    const touch = { pointerType: 'touch' };
    let pans = 0;
    controller.startPan = () => { pans++; };
    down(103, 98, touch);
    clearTimeout(controller.press.timer);
    move(150, 150, touch);
    assert.equal(pans, 1);
    assert.equal(controller.drag, null);
    up(150, 150, touch);
    assert.deepEqual(calls, []);
});

test('a canceled drag places nothing and keeps the tool', (t) => {
    const { controller, calls, down, move, up } = sizingController(t);
    down(103, 98);
    move(150, 150);
    const frames = named(controller, 'frame').length;
    controller.cancelDrag();
    up(200, 200);
    assert.deepEqual(calls, []);
    assert.equal(controller.options.tool, 'place');
    assert.ok(controller.placing);
    assert.equal(named(controller, 'frame').length, frames + 1);
});

test('a drag ends with the tool it started with', (t) => {
    const { controller, calls, down, move, up } = sizingController(t);
    down(103, 98);
    move(150, 150);
    controller.setTool('select');
    assert.equal(controller.drag, null);
    assert.equal(controller.placing, null);
    up(200, 200);
    assert.deepEqual(calls, []);
});

test('a drag keeps the tool for the next one while it is locked or Ctrl was held', (t) => {
    const locked = sizingController(t, { toolLocked: true });
    locked.down(103, 98);
    locked.move(150, 150);
    locked.up(150, 150);
    assert.equal(locked.controller.options.tool, 'place');
    const held = sizingController(t);
    held.down(103, 98, { ctrlKey: true });
    held.move(150, 150);
    held.up(150, 150);
    assert.equal(held.controller.options.tool, 'place');
    assert.ok(held.controller.placing);
});

test('a press released outside the view or while an answer is awaited places nothing', () => {
    const controller = placingController({ tool: 'place', placingType: 'server' });
    controller.applyTool();
    for (const [clientX, clientY] of [[9, 70], [60, 19], [411, 70], [60, 321]]) {
        controller.place({ clientX, clientY }, pressAt());
    }
    controller.waiting = true;
    controller.place({ clientX: 60, clientY: 70 }, pressAt());
    assert.equal(named(controller, 'commit').length, 0);
    assert.ok(controller.placing);
});

test('the preview of the place tool follows the pointer only over the view and outside a drag from a palette', () => {
    const controller = placingController({ tool: 'place', placingType: 'server' });
    controller.applyTool();
    controller.renderPlacing();
    assert.equal(named(controller, 'update').length, 0);
    assert.equal(named(controller, 'clear').length, 0);
    controller.aimPlacing({ clientX: 60, clientY: 70, altKey: true });
    controller.renderPlacing();
    assert.ok(controller.placing.alt);
    assert.deepEqual(named(controller, 'update'), [['update', { x: 50, y: 50 }]]);
    controller.waiting = true;
    controller.renderPlacing();
    assert.equal(named(controller, 'clear').length, 1);
    controller.renderPlacing();
    assert.equal(named(controller, 'clear').length, 1);
    controller.waiting = false;
    controller.external = {};
    controller.aimPlacing({ clientX: 90, clientY: 90, altKey: false });
    controller.renderPlacing();
    assert.ok(controller.placing.alt);
    assert.equal(named(controller, 'update').length, 1);
    controller.external = null;
    controller.aimPlacing({ clientX: 0, clientY: 0, altKey: false }, false);
    controller.renderPlacing();
    assert.equal(named(controller, 'update').length, 1);
});

const paletteItem = (id, extra = {}) => ({ id, x: 13, y: 27, w: 200, h: 100, types: ['server', 'queue'], roots: 2, counts: { queue: 2 }, ...extra });

test('the place tool places an item of the palette before a type', () => {
    const controller = placingController();
    controller.pickPlacing('server');
    controller.pickPlacing(null, paletteItem('pair'));
    assert.equal(controller.placing.type.item.id, 'pair');
    const placing = controller.placing;
    controller.options = { ...controller.options, placingItem: paletteItem('pair') };
    controller.applyTool();
    assert.equal(controller.placing, placing);
    controller.options = { ...controller.options, placingItem: paletteItem('pair', { w: 300 }) };
    controller.applyTool();
    assert.equal(controller.placing.type.w, 300);
    controller.place({ clientX: 60, clientY: 70, altKey: false }, pressAt());
    assert.deepEqual(named(controller, 'commit'), [['commit', 'pair', true, 5]]);
    assert.equal(controller.options.tool, 'select');
    controller.pickPlacing('server');
    assert.equal(controller.options.placingItem, null);
    assert.deepEqual(named(controller, 'OnToolChangedAsync').map((call) => call.slice(1)), [[true, 'server', null, 1], [true, null, 'pair', 2], [false, null, 'pair', 3], [true, 'server', null, 4]]);
});

test('an item of the palette is the same placement only with the same content', () => {
    const type = { name: 'server' };
    assert.ok(samePlacement(type, type));
    assert.ok(samePlacement(null, null));
    assert.ok(!samePlacement(type, { name: 'server' }));
    assert.ok(!samePlacement(type, itemType(paletteItem('a'))));
    assert.ok(samePlacement(itemType(paletteItem('a')), itemType(paletteItem('a'))));
    assert.ok(!samePlacement(itemType(paletteItem('a')), itemType(paletteItem('b'))));
});

test('an item of the palette keeps the places of its elements between the grid lines', () => {
    const bounds = { x: 113, y: 227, w: 200, h: 100 };
    assert.deepEqual(placementAnchor(itemType(paletteItem('a')), bounds), { x: 100, y: 200 });
    assert.deepEqual(placementAnchor({ name: 'server' }, bounds), { x: 213, y: 277 });
    assert.deepEqual(placementAnchor({ name: 'zone', group: true }, bounds), { x: 113, y: 227 });
});

test('an item of the palette nests where every outer element can and counts all of its elements', () => {
    const types = new Map([['server', { name: 'server' }], ['queue', { name: 'queue', max: 3 }], ['vpc', { name: 'vpc', children: ['server'] }], ['any', { name: 'any' }]]);
    const schema = { types };
    const parent = (type) => ({ kind: 'group', type, registered: true });
    const item = itemType(paletteItem('a'));
    assert.ok(canNestAll(schema, item, parent('any')));
    assert.ok(!canNestAll(schema, item, parent('vpc')));
    assert.ok(canNestAll(schema, types.get('server'), parent('vpc')));
    assert.ok(!isFull(schema, item, () => 1));
    assert.ok(isFull(schema, item, () => 2));
    assert.ok(!isFull(schema, types.get('queue'), () => 2));
    assert.ok(isFull(schema, types.get('queue'), () => 3));
    assert.ok(!isFull(schema, types.get('server'), () => 100));
});

function limitedController() {
    const controller = Object.create(DiagramController.prototype);
    const seats = { room: [0, 0, 500, 300], full: [20, 40, 100, 100], empty: [220, 40, 100, 100] };
    const boxes = Object.entries(seats).map(([id, [x, y, w, h]]) => ({ id, kind: 'group', type: id === 'room' ? 'room' : 'seat', x, y, w, h, parent: id === 'room' ? null : 'room', registered: true }));
    const person = (id, parent, x) => ({ id, kind: 'node', type: 'person', x, y: 60, w: 40, h: 40, parent, registered: true });
    const table = new DiagramTable({ version: 1, boxes: [...boxes, person('a', 'full', 40), person('b', null, 600), person('c', null, 700)], links: [] });
    const reasons = [];
    const marks = [];
    Object.assign(controller, {
        reasons,
        marks,
        table,
        schema: { types: new Map([['person', { name: 'person', w: 40, h: 40, attachable: true }], ['room', { name: 'room' }], ['seat', { name: 'seat', maxChildren: 1 }]]), reasons: {} },
        view: { x: 0, y: 0, zoom: 1 },
        options: { snapToGrid: false },
        updateTreeTarget: () => false,
        element: (id) => id,
        mark: (id) => marks.push(id),
        clearMarks() { marks.length = 0; },
        setNotAllowed(value) { controller.blocked = value; },
        showReason: (text) => reasons.push(text),
        hideReason() { },
        hideStickyReason() { },
        markSplit() { },
        drawGuides() { },
        drawExternalPreview() { },
        spliceAt: () => null,
    });
    return controller;
}

test('a full group is not a place to move an element to', () => {
    const controller = limitedController();
    const drag = (roots, parent, extra = {}) => ({ roots, moving: new Set(roots), rootTypes: roots.map(() => 'person'), canReparent: true, parent, ...extra });
    const over = (state, x, y) => {
        state.at = { x, y };
        controller.updateDropTarget(state);
        return [state.target, Boolean(state.nestBlocked), [...controller.marks]];
    };
    const one = drag(['b'], null);
    assert.deepEqual(over(one, 70, 90), [null, true, []]);
    assert.deepEqual(controller.reasons, ['nesting']);
    assert.ok(controller.blocked);
    assert.deepEqual(over(one, 270, 90), ['empty', false, ['empty']]);
    assert.ok(!controller.blocked);
    assert.deepEqual(over(one, 400, 90), ['room', false, ['room']]);
    assert.deepEqual(over(drag(['b', 'c'], null), 270, 90), [null, true, []]);
    assert.deepEqual(over(drag(['a'], 'full'), 70, 90), ['full', false, []]);
    assert.deepEqual(over(drag(['a'], 'full', { copy: true }), 70, 90), ['full', true, []]);
    assert.deepEqual(over(drag(['a'], 'full', { copy: true }), 270, 90), ['empty', false, ['empty']]);
});

test('an element does not split a link over a full group', () => {
    const controller = limitedController();
    controller.root = { getBoundingClientRect: () => ({ left: 0, top: 0 }) };
    controller.spliceAt = () => ({ linkId: 'l' });
    controller.markSplit = (state, split) => { state.split = split; };
    const at = { x: 70, y: 90 };
    const drag = { roots: ['b'], links: new Set(), at, world: at, point: at, dx: 0, dy: 0 };
    const [free, blocked] = [false, true].map((nestBlocked) => {
        const state = { ...drag, nestBlocked };
        controller.updateSplit(state);
        return state.split?.linkId ?? null;
    });
    assert.deepEqual([free, blocked], ['l', null]);
});

test('an element with a hidden branch does not go on a frame', () => {
    const controller = Object.assign(limitedController(), { snapLines: () => null });
    const attachable = (id, parts) => {
        controller.table.boxes.set(id, { ...controller.table.boxes.get(id), ...parts });
        return controller.moveBasis([id], new Set([id]), id).attachable;
    };
    assert.deepEqual([attachable('b', {}), attachable('b', { hiddenBranch: true }), attachable('c', { hiddenLinks: { '': 1 } })], [true, false, true]);
});

test('an element with a hidden link does not split a link', () => {
    const controller = limitedController();
    controller.root = { getBoundingClientRect: () => ({ left: 0, top: 0 }) };
    controller.spliceAt = () => ({ linkId: 'l' });
    controller.markSplit = (state, split) => { state.split = split; };
    const at = { x: 70, y: 90 };
    const split = [undefined, { '': 1 }, { in: 1 }].map((hiddenLinks) => {
        const state = { roots: ['b'], links: new Set(), at, world: at, point: at, dx: 0, dy: 0 };
        controller.table.boxes.set('b', { ...controller.table.boxes.get('b'), hiddenLinks });
        controller.updateSplit(state);
        return state.split?.linkId ?? null;
    });
    assert.deepEqual(split, ['l', null, null]);
});

test('a new element is not selected while the selection is off', () => {
    const controller = limitedController();
    const selected = [];
    Object.assign(controller, { selectionSends: 1, pending: [], setSelection: (ids) => selected.push(...ids), sendSelection() { } });
    controller.options = { selectionEnabled: false };
    controller.selectNew('a', 1);
    assert.deepEqual(selected, []);
    controller.options = { selectionEnabled: true };
    controller.selectNew('a', 1);
    assert.deepEqual(selected, ['a']);
});

test('a full group is not a place to add an element to', () => {
    const controller = limitedController();
    const placed = (type, x, y) => {
        const external = { type, point: { x, y }, client: { x, y }, bounds: { x, y, w: 40, h: 40 } };
        controller.showPlacement(external, { x, y }, false);
        return [external.parent, external.allowed, external.reason, [...controller.marks]];
    };
    const person = controller.schema.types.get('person');
    assert.deepEqual(placed(person, 70, 90), [undefined, false, 'nesting', []]);
    assert.deepEqual(placed(person, 270, 90), ['empty', true, null, ['empty']]);
    assert.deepEqual(placed(person, 400, 90), ['room', true, null, ['room']]);
    assert.deepEqual(placed(person, 600, 90), [null, true, null, []]);
    const item = (roots) => itemType(paletteItem('a', { types: ['person'], roots, counts: {} }));
    assert.deepEqual(placed(item(1), 270, 90), ['empty', true, null, ['empty']]);
    assert.deepEqual(placed(item(2), 270, 90), [undefined, false, 'nesting', []]);
});

test('an element does not attach to the frame of a full group', () => {
    const controller = limitedController();
    assert.equal(controller.frameNear({ x: 220, y: 90 }, 'person', null)?.group, 'empty');
    assert.equal(controller.frameNear({ x: 20, y: 90 }, 'person', null), null);
    assert.equal(controller.frameNear({ x: 20, y: 90 }, 'person', null, 'full')?.group, 'full');
});

test('a quick add does not go into a full group', () => {
    const controller = limitedController();
    const person = controller.schema.types.get('person');
    const at = (x, y) => ({ x: x - 20, y: y - 20, w: 40, h: 40 });
    const beside = { kind: 'beside' };
    assert.equal(controller.placementParent({ kind: 'point' }, person, at(70, 90), null), undefined);
    assert.equal(controller.placementParent({ kind: 'point' }, person, at(270, 90), null), 'empty');
    assert.equal(controller.placementParent({ kind: 'point' }, person, at(600, 90), null), null);
    assert.equal(controller.placementParent(beside, person, at(600, 90), controller.table.boxes.get('a')), undefined);
    assert.equal(controller.placementParent(beside, person, at(600, 90), controller.table.boxes.get('b')), null);
});

test('the group that a view shows is the parent of what is added outside its groups', () => {
    const controller = limitedController();
    const { person } = Object.fromEntries(controller.schema.types);
    const { boxes } = controller.table;
    const root = boxes.get('room');
    boxes.delete('room');
    controller.table.root = root;
    const at = (x, y) => ({ x: x - 20, y: y - 20, w: 40, h: 40 });
    const place = (x, y) => {
        const external = { type: person, point: { x, y }, client: { x, y }, bounds: at(x, y) };
        controller.showPlacement(external, { x, y }, false);
        return [external.parent, external.allowed, [...controller.marks]];
    };
    const drop = (roots, parent, x, y) => {
        const state = { roots, moving: new Set(roots), rootTypes: roots.map(() => 'person'), canReparent: true, parent, at: { x, y } };
        controller.updateDropTarget(state);
        return [state.target, Boolean(state.nestBlocked)];
    };
    assert.deepEqual([controller.table.parentBox(boxes.get('full')), controller.table.ancestors('a')], [root, ['full']]);
    controller.schema.types.get('person').stay = true;
    boxes.get('b').parent = 'room';
    Object.assign(controller, { snapLines: () => [], treeMovers: () => [] });
    assert.equal(controller.arranged(boxes.get('b')), false);
    controller.schema.types.get('room').arranged = true;
    assert.equal(controller.arranged(boxes.get('b')), true);
    controller.schema.types.get('room').arranged = false;
    boxes.get('b').kind = 'node';
    assert.deepEqual(controller.moveBasis(['b'], new Set(['b']), 'b').stays, [{ box: boxes.get('b'), parent: root }]);
    controller.schema.types.get('person').stay = false;
    assert.equal(controller.placementParent({ kind: 'beside' }, person, at(270, 90), boxes.get('b')), 'room');
    assert.deepEqual([place(600, 90), place(270, 90)], [['room', true, ['room']], ['empty', true, ['empty']]]);
    assert.equal(controller.placementParent({ kind: 'point' }, person, at(600, 90), null), 'room');
    assert.deepEqual([drop(['a'], 'full', 600, 90), drop(['a'], 'full', 270, 90)], [['room', false], ['empty', false]]);
    root.locked = true;
    assert.deepEqual([place(600, 90)[1], controller.placementParent({ kind: 'point' }, person, at(600, 90), null), drop(['a'], 'full', 600, 90)[1]], [false, undefined, true]);
    root.locked = false;
    controller.schema.types.get('room').children = ['seat'];
    assert.deepEqual([place(600, 90)[1], controller.placementParent({ kind: 'point' }, person, at(600, 90), null), drop(['a'], 'full', 600, 90)[1]], [false, undefined, true]);
    controller.schema.types.get('room').children = null;
    controller.schema.types.get('room').maxChildren = 2;
    assert.deepEqual([place(600, 90)[1], controller.placementParent({ kind: 'point' }, person, at(600, 90), null), drop(['a'], 'full', 600, 90)[1]], [false, undefined, true]);
});

test('a dropped item of the palette commits its id and its place', () => {
    const calls = [];
    const controller = Object.create(DiagramController.prototype);
    Object.assign(controller, {
        layers: { pending: { append() { } } },
        rejections: 2,
        selectionArgument: () => null,
        focusRoot() { },
        dotnet: { invokeMethodAsync: (...args) => calls.push(args) },
        commit(operation, entry, call) { calls.push(entry.selectNew ?? false); call(9); },
    });
    globalThis.document ??= { createElementNS: () => ({ setAttribute() { }, append() { } }) };
    const drop = { inside: true, allowed: true, bounds: { x: 40, y: 60, w: 200, h: 100 }, parent: 'vpc', type: itemType(paletteItem('pair')), value: null, attach: null, reason: null, startVersion: 7 };
    assert.ok(controller.commitExternal(drop));
    assert.deepEqual(calls, [false, ['CommitItemDropAsync', 'pair', 40, 60, 'vpc', 7, 2, null, 9]]);
});

test('the preview of the palette fits its limits and never grows', () => {
    assert.deepEqual(previewSize({ x: 10, y: 20, width: 84, height: 34 }), { viewBox: [2, 12, 100, 50], width: 100, height: 50 });
    assert.deepEqual(previewSize({ x: 0, y: 0, width: 544, height: 184 }), { viewBox: [-8, -8, 560, 200], width: 280, height: 100 });
    assert.deepEqual(previewSize({ x: 0, y: 0, width: 184, height: 784 }), { viewBox: [-8, -8, 200, 800], width: 50, height: 200 });
});

test('the preview opens beside the palette and stays inside the window', () => {
    const palette = { left: 0, right: 200 };
    const size = { width: 280, height: 200 };
    assert.deepEqual(previewPosition(palette, { top: 300, height: 32 }, size, 1000, 800), { left: 208, top: 216 });
    assert.deepEqual(previewPosition({ left: 800, right: 1000 }, { top: 0, height: 32 }, size, 1000, 800), { left: 512, top: 0 });
});

test('the preview opens below or above the item without room beside the palette', () => {
    const palette = { left: 0, right: 1000 };
    const size = { width: 280, height: 200 };
    assert.deepEqual(previewPosition(palette, { left: 0, top: 40, height: 32 }, size, 1000, 800), { left: 0, top: 80 });
    assert.deepEqual(previewPosition(palette, { left: 0, top: 560, height: 32 }, size, 1000, 800), { left: 0, top: 600 });
    assert.deepEqual(previewPosition(palette, { left: 0, top: 561, height: 32 }, size, 1000, 800), { left: 0, top: 353 });
    assert.deepEqual(previewPosition({ left: 287, right: 1000 }, { left: 900, top: 40, height: 32 }, size, 1000, 800), { left: 720, top: 80 });
    assert.deepEqual(previewPosition({ left: 288, right: 1000 }, { left: 900, top: 140, height: 32 }, size, 1000, 800), { left: 0, top: 56 });
});

test('the text of an editor is compared as the editor holds it', () => {
    assert.equal(editedText('a\r\nb\rc\nd', 2), 'a\nb\nc\nd');
    assert.equal(editedText('a \r\n b', 1), 'a b');
    assert.equal(editedText('a b', 1), 'a b');
});

test('an editor that closes without a change writes nothing', (t) => {
    withGlobals(t, { getComputedStyle: () => ({}) });
    for (const [text, maxLines, shown, edited] of [['x\r\ny', 2, 'x\ny', 'x\nz'], ['x\r\ny', 1, 'x\ny', 'x z']]) {
        const calls = [];
        const input = { value: '', classList: { add() { } }, setAttribute() { }, focus() { }, select() { } };
        const label = { hasAttribute: () => false, getAttribute: (name) => (name === 'data-label' ? text : null), setAttribute() { } };
        const controller = Object.create(DiagramController.prototype);
        Object.assign(controller, {
            table: { version: 3, boxes: new Map([['a', { id: 'a', x: 0, y: 0, w: 10, h: 10 }]]), links: new Map() },
            options: { optimistic: false },
            view: { x: 0, y: 0, zoom: 1 },
            sink: input,
            editableSlots: () => [{ name: 'label', maxLines }],
            element: () => null,
            slotElement: () => label,
            commit: () => calls.push('commit'),
            closeEditor() { calls.push('close'); this.editor = null; },
        });
        for (const name of ['endLinking', 'hideReason', 'setSpace', 'showRing', 'placeEditor', 'revealEditing', 'placeSelectionBar']) {
            controller[name] = () => { };
        }
        controller.openEditor('a', 'label', false);
        input.value = shown;
        controller.finishEdit(true);
        assert.deepEqual(calls, ['close']);
        controller.openEditor('a', 'label', false);
        input.value = edited;
        controller.finishEdit(true);
        assert.deepEqual(calls, ['close', 'commit']);
    }
});

test('a button of an element is pressed by its name and does not change the selection', () => {
    const calls = [];
    const controller = Object.create(DiagramController.prototype);
    const parent = { getAttribute: () => 'a' };
    Object.assign(controller, {
        canvas: { contains: () => true },
        table: { boxes: new Map([['a', { id: 'a' }]]), links: new Map() },
        options: {},
        panTool: () => true,
        answered: (answer) => answer,
        track: () => { },
        setSelection: () => calls.push(['select']),
        dotnet: { invokeMethodAsync: (...args) => { calls.push(args); return Promise.resolve(); } },
    });
    const target = (disabled) => ({
        closest: (selector) => {
            if (selector === '.mussel-diagram-button:not([data-disabled])') {
                return disabled ? null : { parentElement: parent, getAttribute: (name) => ({ 'data-button': 'run' })[name] };
            }
            return selector.includes('.mussel-diagram-node') ? parent : null;
        },
    });
    const hit = controller.hit({ target: target(false) });
    assert.deepEqual(hit, { kind: 'button', id: 'a', name: 'run' });
    assert.deepEqual(controller.hit({ target: target(true) }), { kind: 'element', id: 'a', box: true });
    controller.click({ hit });
    assert.deepEqual(calls, [['OnElementButtonClickedAsync', 'a', 'run']]);
});

test('the arrows and the handles keep clear of the buttons of an element', (t) => {
    withGlobals(t, { document: { createElementNS: () => ({ attributes: new Map(), setAttribute(name, value) { this.attributes.set(name, value); } }) } });
    const part = (attributes) => ({ getAttribute: (name) => attributes[name] ?? null });
    const controller = Object.create(DiagramController.prototype);
    const box = { id: 'a', kind: 'node', x: 100, y: 100, w: 100, h: 50, whole: true, connectable: true };
    const buttons = [part({ 'data-side': 'right', 'data-reach': '28', transform: 'translate(108,15)' })];
    Object.assign(controller, {
        view: { x: 0, y: 0, zoom: 0.5 },
        options: { connectEnabled: true },
        table: { boxes: new Map([['a', box]]), ancestors: () => [] },
        hover: { id: 'a', shown: true, timer: 0 },
        element: () => ({ querySelector: () => part({ 'data-side': 'left' }), querySelectorAll: () => buttons }),
        badgeSet: () => null,
        layers: { arrows: { contains: () => false, replaceChildren() { } } },
        panTool: () => false,
        point: ({ x, y }) => ({ x: x / 2, y: y / 2 }),
    });
    const tips = Object.fromEntries(controller.arrowElements().map((arrow) => [arrow.attributes.get('data-arrow'), arrow.attributes.get('d').slice(1).split('L')[0]]));
    assert.deepEqual(tips, { top: '150,54', right: '274,125', bottom: '150,196', left: '38,125' });
    controller.updateHover({ x: 272, y: 125, target: null });
    assert.ok(controller.hover.shown);
    controller.updateHover({ x: 300, y: 125, target: null });
    assert.equal(controller.hover, null);

    assert.deepEqual(controller.buttonZones(box), [{ left: 208, top: 115, right: 228, bottom: 135 }]);
    const places = () => Object.fromEntries(controller.resizeHandles(box).map((handle) => [handle.attributes.get('data-handle'), Number(handle.attributes.get('y')) + (Number(handle.attributes.get('height')) / 2)]));
    assert.notEqual(places().e, 125);
    buttons.length = 0;
    assert.equal(places().e, 125);
});

test('a pick takes presses and keys and leaves the tool as it is', (t) => {
    const controller = placingController({ tool: 'place', placingType: 'server', picking: 3 });
    const calls = [];
    Object.assign(controller, {
        answered: (answer) => answer,
        track: () => { },
        clearHover: () => { },
        flushNudge: () => { },
        updateModifiers: () => { },
        setSelection: () => calls.push(['select']),
        runCommand: (command) => calls.push(['command', command.name]),
        busy: () => false,
        isTyping: () => false,
        isSurface: () => true,
        stopsHistory: () => false,
        leavesAtEnd: () => false,
        root: { ...controller.root, contains: () => true },
        dotnet: { invokeMethodAsync: (...args) => { calls.push(args); return Promise.resolve(); } },
        commandMap: new Map([['delete', { name: 'Delete', enabled: true, local: false }], ['ctrl+0', { name: 'ZoomToFit', enabled: true, local: true }]]),
        placing: null,
        press: null,
        drag: null,
        selection: new Set(['a']),
    });
    assert.ok(controller.panTool());
    assert.equal(controller.placeType(), null);
    assert.equal(controller.typingTarget(), null);
    for (const hit of [{ kind: 'element', id: 'a', box: true }, { kind: 'badge', id: 'b', index: 0 }, { kind: 'handle', id: 'c', handle: 'e' }, { kind: 'background' }]) {
        controller.click({ hit });
    }
    assert.deepEqual(calls.splice(0), [['OnPickedAsync', 'a', 3], ['OnPickedAsync', 'b', 3], ['OnPickedAsync', 'c', 3]]);
    const press = (key, extra = {}) => {
        let prevented = false;
        controller.onKeyDown({ key, code: key, target: null, preventDefault() { prevented = true; }, ...extra });
        return prevented;
    };
    assert.ok(press('Delete'));
    assert.deepEqual(calls.splice(0), []);
    Object.assign(controller, { touches: new Map(), pinch: null, pan: null, external: null });
    controller.options.contextMenu = true;
    controller.requestKeyMenu = () => calls.push(['menu']);
    controller.requestMenu = () => calls.push(['menu']);
    controller.swallowKeyMenu = () => { };
    controller.pressTarget = () => ({ kind: 'element', id: 'a' });
    assert.ok(press('ContextMenu'));
    let prevented = false;
    controller.onContextMenu({ target: null, preventDefault() { prevented = true; } });
    assert.ok(prevented);
    for (const twice of [false, true]) {
        controller.notifyClick({ hit: { kind: 'element', id: 'a' }, world: { x: 0, y: 0 } }, twice);
    }
    withGlobals(t, { document: { elementFromPoint: () => ({ closest: () => null }) } });
    controller.removeBend = () => calls.push(['bend']);
    controller.pressTarget = () => ({ kind: 'element', id: 'a', route: { part: 'bend' } });
    controller.onDoubleClick({ clientX: 0, clientY: 0 });
    assert.deepEqual(calls.splice(0), []);
    assert.ok(press('0', { ctrlKey: true }));
    assert.deepEqual(calls.splice(0), [['command', 'ZoomToFit']]);
    press('Escape');
    assert.deepEqual(calls.splice(0), [['OnPickedAsync', null, 3]]);
    assert.equal(controller.options.tool, 'place');
    controller.options.picking = null;
    assert.equal(controller.placeType()?.name, 'server');
});

test('an exported picture has no parts to press and no marks of the view without overlays', () => {
    const cleaned = (overlays, picking) => {
        const removed = [];
        const classes = new Set(['mussel-diagram-link', 'mussel-diagram-error', 'mussel-diagram-mismatched', 'mussel-diagram-state-down']);
        classes.remove = (name) => classes.delete(name);
        const parts = new Map(['.mussel-diagram-link-hit', '.mussel-diagram-group-hit', '.mussel-diagram-button', 'title', '.mussel-diagram-badges'].map((name) => [name, { remove() { removed.push(name); } }]));
        parts.set('.mussel-diagram-mismatched', { classList: classes });
        const attributes = new Set(['data-highlighting', ...(picking ? ['data-picking'] : [])]);
        cleanExport({
            querySelector: (selector) => parts.get(selector) ?? null,
            querySelectorAll: (selector) => selector.split(', ').map((part) => parts.get(part)).filter(Boolean),
            hasAttribute: (name) => attributes.has(name),
            removeAttribute: (name) => attributes.delete(name),
        }, overlays);
        return [removed.length, [...classes].length, attributes.has('data-highlighting')];
    };
    assert.deepEqual([cleaned(true, false), cleaned(true, true), cleaned(false, false)], [[4, 4, true], [4, 4, false], [5, 1, false]]);
});

test('a press while picking goes to the view and a long one opens no menu', (t) => {
    for (const [picking, started] of [[null, false], [4, true]]) {
        const { controller, down } = sizingController(t, { tool: 'select', picking });
        let captured = false;
        controller.root.setPointerCapture = () => { captured = true; };
        controller.pressTarget = () => ({ kind: 'element', id: 'a' });
        down(100, 100, { target: { closest: () => ({}) } });
        clearTimeout(controller.press?.timer);
        assert.deepEqual([captured, Boolean(controller.press)], [started, started]);
    }
    for (const [picking, menus] of [[null, 1], [4, 0]]) {
        const { controller, up } = sizingController(t, { tool: 'select', picking, contextMenu: true });
        let asked = 0;
        Object.assign(controller, { dotnet: {}, requestMenu() { asked++; }, click() { }, press: { pointerId: 1, long: true, hit: { kind: 'background' }, x: 1, y: 1 } });
        up(1, 1);
        assert.equal(asked, menus);
    }
});

test('a pick starts by committing the text that is edited and closing the type picker', () => {
    const controller = placingController();
    const calls = [];
    for (const name of ['finishEdit', 'closePicker', 'connectBar', 'syncSink', 'applyDetail', 'clearHover', 'endLinking', 'applyTool', 'refreshDrag', 'applyOptionClasses', 'syncScrollBars', 'updateGrid', 'updatePages', 'drawSelection']) {
        controller[name] = (...args) => (['finishEdit', 'closePicker'].includes(name) ? calls.push([name, ...args]) : undefined);
    }
    Object.assign(controller, { labels: { tooltips: true }, view: { x: 0, y: 0, zoom: 1 } });
    const options = { minZoom: 0.1, maxZoom: 4, tool: 'select' };
    controller.setOptions(options);
    assert.deepEqual(calls, []);
    controller.setOptions({ ...options, picking: 1 });
    assert.deepEqual(calls.splice(0), [['finishEdit', true], ['closePicker']]);
    controller.setOptions({ ...options, picking: 1 });
    assert.deepEqual(calls, []);
});

test('the paste event and the buttons beside the selection wait for a pick', () => {
    const { controller, event } = pastingController({}, { picking: 1 });
    const pasted = event();
    controller.onPaste(pasted);
    assert.deepEqual([pasted.prevented, controller.ran], [true, []]);

    for (const [picking, shown] of [[1, false], [null, true]]) {
        const bar = { width: 40, height: 20, shown: false, element: { getAttribute: () => '0', style: {} } };
        const view = Object.assign(Object.create(DiagramController.prototype), { bar, options: { picking }, selectionMark: 0, selection: new Set(['a']), view: { x: 0, y: 0, zoom: 1 }, size: { width: 400, height: 300 }, connectBar() { }, selectionBounds: () => ({ x: 100, y: 100, w: 50, h: 50, width: 50, height: 50 }) });
        view.placeSelectionBar();
        assert.equal(bar.shown, shown);
    }
});

test('data dropped in the group that a view shows goes to that group', () => {
    for (const [root, expected] of [[null, null], [{ id: 'g' }, 'g'], [{ id: 'g', locked: true }, null]]) {
        const { controller, event } = receivingController();
        controller.table.root = root;
        controller.boxAt = () => null;
        controller.onDrop(event(['text/plain']));
        const sent = controller.calls.find((call) => call[0] === 'OnExternalDataAsync');
        assert.equal(sent.at(-1), expected);
    }
});

test('a line that is drawn has the look of the kind of either port', (t) => {
    withGlobals(t, { document: { createElementNS: () => ({ attributes: new Map(), setAttribute(name, value) { this.attributes.set(name, value); } }) } });
    const controller = Object.create(DiagramController.prototype);
    controller.schema = { linkTypes: new Map([['arrow', { style: 'a;' }]]), portKinds: new Map([['main', { style: 'b;' }]]) };
    const styleOf = (...ports) => controller.previewLine('arrow', 'M0,0', ...ports).attributes.get('style');
    assert.deepEqual([styleOf(), styleOf({ kind: 'main' }, undefined), styleOf(null, { kind: 'main' }), styleOf({ kind: 'other' }, { kind: 'main' })], ['a;', 'a;b;', 'a;b;', 'a;b;']);
});

test('another group to show ends the drag, the link and the type picker', () => {
    const table = (root) => ({ version: 1, boxes: [], links: [], root });
    for (const [from, to, ends] of [[null, { id: 'g' }, true], [{ id: 'g' }, null, true], [{ id: 'g' }, { id: 'g', w: 5 }, false]]) {
        const calls = [];
        const controller = Object.create(DiagramController.prototype);
        controller.table = { root: from, set() { throw new Error('stop'); } };
        for (const name of ['cancelDrag', 'endLinking', 'closePicker']) {
            controller[name] = () => calls.push(name);
        }
        assert.throws(() => controller.setTable(table(to), false), /stop/);
        assert.deepEqual(calls, ends ? ['cancelDrag', 'endLinking', 'closePicker'] : []);
    }
});

test('a drag from a badge or a button moves the element', () => {
    for (const kind of ['badge', 'collapse', 'button']) {
        const calls = [];
        const pressed = (id, movable = true) => {
            const controller = Object.create(DiagramController.prototype);
            Object.assign(controller, {
                options: {},
                touches: new Map(),
                table: { boxes: new Map([['a', { id: 'a' }]]), links: new Map([['l', { id: 'l' }]]) },
                press: { pointerId: 1, x: 10, y: 10, threshold: 4, timer: 0, hit: { kind, id, index: 0 } },
                connectTool: () => false,
                panTool: () => false,
                startMove(press) { calls.push(['move', press.hit.id]); this.drag = movable ? { kind: 'move' } : null; return movable; },
                click: (press) => calls.push(['click', press.hit.id]),
                finishDrag() { calls.push(['drop']); this.drag = null; },
                point: () => ({ x: 0, y: 0 }),
                root: { classList: { add() { } } },
            });
            for (const name of ['aimLinking', 'aimPlacing', 'focusPressed', 'aimPan', 'captureCover', 'placeSelectionBar', 'clearHover', 'requestFrame', 'notifyClick']) {
                controller[name] = () => { };
            }
            return controller;
        };
        const drag = (controller, x) => {
            controller.onPointerMove({ pointerId: 1, pointerType: 'mouse', clientX: x, clientY: 10 });
            controller.onPointerUp({ pointerId: 1, clientX: x, clientY: 10 });
            return calls.splice(0);
        };
        assert.deepEqual(drag(pressed('a'), 13), [['click', 'a']]);
        assert.deepEqual(drag(pressed('a'), 14), [['move', 'a'], ['drop']]);
        assert.deepEqual(drag(pressed('a', false), 300), [['move', 'a']]);
        assert.deepEqual(drag(pressed('l'), 300), []);
    }
});

test('Alt works on a placement without a move of the pointer', () => {
    const controller = placingController({ tool: 'place', placingType: 'server' });
    controller.applyTool();
    Object.assign(controller.placing, { inside: true, point: { x: 5, y: 5 } });
    controller.calls.length = 0;
    controller.updatePlacement({ key: 'Alt', altKey: true });
    assert.ok(controller.placing.alt);
    controller.updatePlacement({ key: 'Alt', altKey: true });
    controller.updatePlacement({ key: 'Shift', altKey: false });
    assert.deepEqual(controller.calls, [['frame']]);

    const external = { alt: false, inside: true, point: { x: 7, y: 7 }, type: { name: 'server' } };
    controller.external = external;
    controller.calls.length = 0;
    controller.updatePlacement({ key: 'Alt', altKey: true });
    assert.deepEqual([external.alt, controller.calls], [true, [['update', { x: 7, y: 7 }]]]);
    external.inside = false;
    controller.calls.length = 0;
    controller.updatePlacement({ key: 'Alt', altKey: false });
    assert.deepEqual([external.alt, controller.calls], [false, []]);
});

test('a resize goes on while the links it holds stay the same', () => {
    const controller = Object.create(DiagramController.prototype);
    const links = new Map([['g', new Set(['x'])], ['gate', new Set(['y'])]]);
    controller.table = { linksOf: (ids) => new Set(ids.flatMap((id) => [...links.get(id)])) };
    const drag = { kind: 'resize', id: 'g', held: ['g', 'gate'], links: new Set(['x', 'y']) };
    assert.equal(controller.dragSetsChanged(drag), false);
    links.set('gate', new Set());
    assert.equal(controller.dragSetsChanged(drag), true);
});

test('a fit to a view without a size is made again when the view gets its size', () => {
    const views = [];
    const make = () => {
        const controller = Object.create(DiagramController.prototype);
        Object.assign(controller, {
            options: { minZoom: 0.1, maxZoom: 4 },
            root: { clientWidth: 0, clientHeight: 0 },
            size: { width: 0, height: 0 },
            view: { x: 0, y: 0, zoom: 1 },
            table: { boxes: new Map([['a', {}]]), links: new Map() },
            selection: new Set(['a']),
            boundsOf: () => ({ x: 100, y: 100, width: 200, height: 100 }),
            drawnBounds: (bounds) => bounds,
            foldGesture() { },
            applyView() { },
            notifyViewport() { views.push(this.view); },
        });
        return controller;
    };
    const show = (controller) => {
        Object.assign(controller.root, { clientWidth: 440, clientHeight: 240 });
        controller.onResize();
        return views.at(-1);
    };
    const fitted = { zoom: 2, x: -180, y: -180 };
    for (const fit of [(c) => c.fit({ x: 100, y: 100, width: 200, height: 100 }, 20), (c) => c.fitAll(20), (c) => c.fitSelection(20)]) {
        const controller = make();
        fit(controller);
        assert.deepEqual(show(controller), fitted);
        controller.root.clientWidth = 640;
        controller.onResize();
        assert.deepEqual(views.at(-1), { zoom: 2, x: -80, y: -180 });
    }
    const moved = make();
    moved.fitAll(20);
    moved.setView(1, 200, 150);
    assert.deepEqual(show(moved), { zoom: 1, x: 20, y: -30 });
    const limited = make();
    limited.fit({ x: 100, y: 100, width: 200, height: 100 }, 20, 1);
    assert.deepEqual(show(limited), { zoom: 1, x: 20, y: -30 });
});

function hoverSource(t) {
    t.mock.timers.enable({ apis: ['setTimeout'] });
    const calls = [];
    const element = { dataset: {}, addEventListener() { }, removeEventListener() { }, querySelector: () => null };
    const source = new DragSource(element, null, { invokeMethodAsync: async (...args) => { calls.push(args); } });
    const row = (type, item) => ({ hasAttribute: () => false, getAttribute: (name) => (name === 'data-mussel-type' ? type : (item ? JSON.stringify(item) : null)) });
    const over = (target, extra = {}) => source.hover({ pointerType: 'mouse', buttons: 0, target: { closest: () => target }, ...extra });
    return { calls, source, row, over };
}

test('resting on an item of the palette asks for its preview once', (t) => {
    const { calls, source, row, over } = hoverSource(t);
    const server = row('server');
    over(server);
    t.mock.timers.tick(399);
    over(server);
    assert.equal(calls.length, 0);
    t.mock.timers.tick(1);
    assert.deepEqual(calls, [['ShowPreview', 'server', null, 1]]);
    over(row(null, paletteItem('pair')));
    t.mock.timers.tick(100);
    assert.deepEqual(calls.slice(1), [['ShowPreview', null, null, 2], ['ShowPreview', null, 'pair', 3]]);
    source.leaveRow();
    source.leaveRow();
    assert.deepEqual(calls.slice(3), [['ShowPreview', null, null, 4]]);
});

test('touch and a held button ask for no preview and a press takes it away', (t) => {
    const { calls, source, row, over } = hoverSource(t);
    over(row('server'), { pointerType: 'touch' });
    t.mock.timers.tick(1000);
    over(row('server'), { buttons: 1 });
    t.mock.timers.tick(1000);
    assert.equal(calls.length, 0);
    const server = row('server');
    over(server);
    source.down({ button: 2 });
    t.mock.timers.tick(1000);
    assert.equal(calls.length, 0);
    over(row('queue'));
    t.mock.timers.tick(400);
    source.down({ button: 2 });
    assert.deepEqual(calls, [['ShowPreview', 'queue', null, 1], ['ShowPreview', null, null, 2]]);
});

test('a disabled item has no preview', (t) => {
    const { calls, row, over } = hoverSource(t);
    over(row('server'));
    t.mock.timers.tick(400);
    over({ ...row('queue'), hasAttribute: (name) => name === 'data-disabled' });
    t.mock.timers.tick(1000);
    assert.deepEqual(calls, [['ShowPreview', 'server', null, 1], ['ShowPreview', null, null, 2]]);
});

test('a source that goes away takes its preview with it', (t) => {
    const { calls, source, row, over } = hoverSource(t);
    let hidden = 0;
    source.element.querySelector = () => ({ hidePopover() { hidden++; } });
    over(row('server'));
    t.mock.timers.tick(400);
    source.dispose();
    assert.deepEqual([hidden, calls.slice(1)], [1, [['ShowPreview', null, null, 2]]]);
});

test('the first address of a list of URLs is read', () => {
    assert.equal(externalUrl('# comment\r\n\r\n https://a.example/ \r\nhttps://b.example/'), 'https://a.example/');
    assert.equal(externalUrl(''), null);
    assert.equal(externalUrl(`data:${'x'.repeat(8187)}`)?.length, 8192);
    assert.equal(externalUrl(`data:${'x'.repeat(8188)}`), null);
});

test('folders are left out of the dropped files', () => {
    const file = { name: 'a.png' };
    const item = (kind, value, isDirectory) => ({ kind, webkitGetAsEntry: () => ({ isDirectory }), getAsFile: () => value });
    const getData = (type) => (type === 'text/plain' ? 'hello' : '');
    assert.deepEqual(externalContent({ items: [item('file', file, false), item('file', { name: 'folder' }, true), item('string', null, false)], files: [], getData }), { files: [file], text: 'hello', url: null });
    assert.deepEqual(externalContent({ files: [file], getData: () => '' }), { files: [file], text: null, url: null });
});

test('the drop effect is one the source allows', () => {
    assert.deepEqual(['copy', 'copyMove', 'all', 'uninitialized', 'link', 'linkMove', 'move'].map(dropEffectOf), ['copy', 'copy', 'copy', 'copy', 'link', 'link', 'move']);
});

test('an element whose tree has its root in a folded group is arranged', () => {
    const controller = Object.create(DiagramController.prototype);
    const boxes = [
        { id: 'root', kind: 'node', type: 'central', x: 0, y: 0, w: 100, h: 50 },
        { id: 'a', kind: 'node', type: 'topic', x: 200, y: 0, w: 100, h: 50 },
        { id: 'band', kind: 'group', type: 'vpc', folded: true, x: 0, y: 200, w: 200, h: 40 },
        { id: 'b', kind: 'node', type: 'topic', x: 300, y: 200, w: 100, h: 50, treeFlow: 'mindmap' },
        { id: 'c', kind: 'node', type: 'topic', x: 500, y: 200, w: 100, h: 50 },
    ];
    const links = [
        { id: 'root-a', source: 'root', target: 'a', tree: true },
        { id: 'hidden-b', source: 'hidden', sourceBand: 'band', target: 'b', tree: true },
        { id: 'b-c', source: 'b', target: 'c', tree: true },
    ];
    Object.assign(controller, {
        table: new DiagramTable({ version: 1, boxes, links }),
        schema: { types: new Map([['central', { treeFlow: 'right' }]]) },
    });
    const arranged = (id) => controller.arranged(controller.table.boxes.get(id));
    assert.deepEqual(['root', 'a', 'band', 'b', 'c'].map(arranged), [false, true, false, true, false]);
    assert.deepEqual(['a', 'b', 'c'].map((id) => controller.arrangedFlow(id)), ['right', 'mindmap', null]);
    assert.deepEqual([...controller.table.links.values()].map((link) => controller.treeFlow(link)), ['right', null, null]);
});

function receivingController(options = {}) {
    const calls = [];
    const classes = new Set();
    const handled = Promise.withResolvers();
    const controller = Object.create(DiagramController.prototype);
    const root = {
        contains: (target) => target?.inside === true,
        classList: { toggle: (name, on) => (on ? classes.add(name) : classes.delete(name)) },
        getBoundingClientRect: () => ({ left: 10, top: 20 }),
    };
    Object.assign(controller, {
        calls,
        classes,
        handled,
        options: { externalDrop: true, ...options },
        table: { root: null },
        root,
        sink: { inside: true, closest: () => ({}) },
        view: { x: 0, y: 0, zoom: 2 },
        received: new Map(),
        receivedNumber: 0,
        dotnet: { invokeMethodAsync: (...args) => { calls.push(args); return handled.promise; } },
        cover: { inside: true, cover: true },
        underCover: () => ({ inside: true }),
        pressTarget: ({ target }) => (target === controller.cover ? { kind: 'background' } : { kind: 'element', id: 'a' }),
        finishEdit() { calls.push(['finishEdit']); },
        closePicker() { calls.push(['closePicker']); },
        focusRoot() { calls.push(['focusRoot']); },
        foldGesture() { },
        boxAt: (point, filter) => [{ id: 'locked', kind: 'group', locked: true }, { id: 'folded', kind: 'group', folded: true }, { id: 'node', kind: 'node' }, { id: 'zone', kind: 'group' }].find(filter),
    });
    const event = (types, extra = {}) => {
        const result = {
            target: { inside: true, closest: () => null },
            defaultPrevented: false,
            clientX: 110,
            clientY: 60,
            dataTransfer: { types, effectAllowed: 'all', dropEffect: 'none', files: types.includes('Files') ? [{ name: 'a.png', size: 3, type: 'image/png', lastModified: 9 }] : [], getData: (type) => (types.includes(type) ? (type === 'text/plain' ? 'hello' : 'https://a.example/') : '') },
            preventDefault() { result.prevented = true; },
            ...extra,
        };
        return result;
    };
    return { controller, event };
}

test('a view with a handler takes files, addresses and text over it', () => {
    const { controller, event } = receivingController();
    for (const types of [['Files'], ['text/uri-list'], ['text/plain']]) {
        const over = event(types);
        controller.onDragOver(over);
        assert.deepEqual([over.prevented, over.dataTransfer.dropEffect, controller.classes.has('mussel-diagram-receiving')], [true, 'copy', true], types[0]);
    }
    for (const over of [event(['text/html']), event(['Files'], { target: { inside: false } }), event(['Files'], { defaultPrevented: true })]) {
        controller.onDragOver(event(['Files']));
        controller.onDragOver(over);
        assert.deepEqual([over.prevented, controller.classes.size], [undefined, 0]);
    }
});

test('a view without a handler keeps the browser from opening files and addresses', async () => {
    const { controller, event } = receivingController({ externalDrop: false });
    for (const [types, prevented] of [[['Files'], true], [['text/uri-list'], true], [['text/plain'], undefined]]) {
        const over = event(types, {});
        over.dataTransfer.dropEffect = 'copy';
        controller.onDragOver(over);
        assert.equal(controller.classes.size, 0);
        const drop = event(types);
        controller.onDrop(drop);
        assert.deepEqual([over.prevented, drop.prevented, controller.classes.size], [prevented, prevented, 0], types[0]);
        assert.equal(over.dataTransfer.dropEffect, prevented ? 'none' : 'copy');
    }
    assert.deepEqual(controller.calls, []);
});

test('text dropped on a field in the view is left to the field', () => {
    const { controller, event } = receivingController();
    const field = (type) => ({ inside: true, closest: () => ({ type }) });
    for (const [types, target, prevented] of [[['text/plain'], field('text'), undefined], [['Files'], field('text'), true], [['Files'], field('file'), undefined], [['text/plain'], controller.sink, true]]) {
        const over = event(types, { target });
        controller.onDragOver(over);
        assert.equal(over.prevented, prevented);
    }
});

test('a drop sends what was dropped and keeps it until the handler completes', async () => {
    const { controller, event } = receivingController();
    controller.onDragOver(event(['Files']));
    const drop = event(['Files', 'text/plain', 'text/uri-list']);
    controller.onDrop(drop);
    assert.deepEqual([controller.classes.size, controller.pointerInput], [0, true]);
    assert.deepEqual(controller.calls, [
        ['finishEdit'], ['closePicker'], ['focusRoot'],
        ['OnExternalDataAsync', 1, false, ['a.png'], [3], ['image/png'], [9], true, 'https://a.example/', 50, 20, 'a', 'zone'],
    ]);
    assert.equal(controller.readExternal(1, 0).name, 'a.png');
    assert.equal(await controller.readExternal(1, null).text(), 'hello');
    controller.handled.reject(new Error('failed'));
    await new Promise(setImmediate);
    assert.throws(() => controller.readExternal(1, 0), /until the handler completes/);
});

test('a drop while the place tool is picked finds the element under its cover', () => {
    const { controller, event } = receivingController();
    controller.onDrop(event(['text/plain'], { target: controller.cover }));
    assert.equal(controller.calls.at(-1)[11], 'a');
});

test('a drop on the background has no element and an empty drop sends nothing', () => {
    const { controller, event } = receivingController();
    controller.pressTarget = () => ({ kind: 'background' });
    controller.boxAt = () => null;
    controller.onDrop(event(['text/plain']));
    assert.deepEqual(controller.calls.at(-1), ['OnExternalDataAsync', 1, false, [], [], [], [], true, null, 50, 20, null, null]);
    controller.calls.length = 0;
    const empty = event(['Files']);
    empty.dataTransfer.files = [];
    controller.onDrop(empty);
    assert.deepEqual(controller.calls, [['finishEdit'], ['closePicker'], ['focusRoot']]);
});

test('a text that is only a web address is an address too', () => {
    assert.deepEqual(['https://a.example/b', ' HTTP://a.example ', 'see https://a.example', 'https://a.example b', 'ftp://a.example', 'https://', '', null].map(addressOf), ['https://a.example/b', 'HTTP://a.example', null, null, null, null, null, null]);
    assert.equal(addressOf(`https://${'x'.repeat(8184)}`)?.length, 8192);
    assert.equal(addressOf(`https://${'x'.repeat(8185)}`), null);
    const data = (list) => ({ files: [], getData: (type) => (type === 'text/plain' ? 'https://text.example/' : list) });
    assert.equal(externalContent(data('https://list.example/')).url, 'https://list.example/');
    assert.equal(externalContent(data('')).url, 'https://text.example/');
});

test('the images and the first texts of the clipboard are its content', async () => {
    const item = (parts) => ({ types: Object.keys(parts), getType: async (type) => new Blob([parts[type]], { type }) });
    const content = await clipboardContent([item({ 'text/html': '<b>1</b>', 'text/plain': 'one', 'image/svg+xml': '<svg/>', 'web custom': 'x' }), item({ 'text/plain': 'two', 'image/png': 'png' })]);
    assert.deepEqual([content.text, content.html, content.url], ['one', '<b>1</b>', null]);
    assert.deepEqual(content.files.map((file) => [file.name, file.type]), [['image.svg', 'image/svg+xml'], ['image.png', 'image/png']]);
    assert.equal(await content.files[1].text(), 'png');
    assert.deepEqual(await clipboardContent([]), { files: [], text: null, url: null, html: '' });
    assert.equal((await clipboardContent([item({ 'text/plain': 'https://a.example/' })])).url, 'https://a.example/');
});

function withGlobals(t, values) {
    for (const [name, value] of Object.entries(values)) {
        const before = Object.getOwnPropertyDescriptor(globalThis, name);
        Object.defineProperty(globalThis, name, { value, configurable: true, writable: true });
        t.after(() => (before ? Object.defineProperty(globalThis, name, before) : delete globalThis[name]));
    }
}

const fakeParser = (attributes) => class {
    parseFromString() {
        return { querySelector: () => (attributes ? { getAttribute: (name) => attributes[name] ?? null } : null) };
    }
};

test('the elements of a copy are found in its HTML', (t) => {
    withGlobals(t, { DOMParser: fakeParser({ 'data-mussel-diagram': '{}', 'data-mussel-copy': 'c1' }) });
    assert.deepEqual(copiedElements('<div data-mussel-diagram="{}" data-mussel-copy="c1"></div>'), { json: '{}', id: 'c1' });
    assert.equal(copiedElements('<b>hello</b>'), null);
    assert.equal(copiedElements(undefined), null);
    withGlobals(t, { DOMParser: fakeParser({ 'data-mussel-diagram': '{}' }) });
    assert.equal(copiedElements('data-mussel-diagram').id, '');
    withGlobals(t, { DOMParser: fakeParser({ 'data-mussel-diagram': '' }) });
    assert.equal(copiedElements('data-mussel-diagram'), null);
    withGlobals(t, { DOMParser: fakeParser(null) });
    assert.equal(copiedElements('data-mussel-diagram'), null);
});

function fakeClipboard(t, clipboard) {
    withGlobals(t, { navigator: { clipboard }, ClipboardItem: class { constructor(parts) { this.parts = parts; } } });
}

test('a write to the clipboard is opened before its content is known', async (t) => {
    const written = [];
    fakeClipboard(t, {
        write: async ([item]) => {
            written.push('opened');
            for (const [type, part] of Object.entries(item.parts)) {
                const blob = await part;
                written.push([type, blob.type, await blob.text()]);
            }
        },
    });
    const write = openClipboardWrite(['text/html', 'text/plain']);
    assert.deepEqual(written, ['opened']);
    write.resolve({ 'text/html': '<b>1</b>', 'text/plain': 'one' });
    assert.equal(await write.done, true);
    assert.deepEqual(written, ['opened', ['text/html', 'text/html', '<b>1</b>'], ['text/plain', 'text/plain', 'one']]);
    const dropped = openClipboardWrite(['text/plain']);
    dropped.reject();
    assert.equal(await dropped.done, false);
});

test('a page that cannot write to the clipboard says so', async (t) => {
    fakeClipboard(t, { write: () => { throw new Error('no'); } });
    assert.equal(await openClipboardWrite(['text/plain']).done, false);
    fakeClipboard(t, undefined);
    assert.equal(openClipboardWrite(['text/plain']), null);
    fakeClipboard(t, { write: async () => { } });
    withGlobals(t, { ClipboardItem: undefined });
    assert.equal(openClipboardWrite(['text/plain']), null);
});

test('an item replaced while the tool places it changes the outline where it is', () => {
    const controller = placingController({ tool: 'place', placingItem: paletteItem('pair') });
    controller.applyTool();
    const { placing } = controller;
    controller.aimPlacing({ clientX: 60, clientY: 70, altKey: false });
    controller.calls.length = 0;
    controller.options = { ...controller.options, placingItem: { ...paletteItem('pair'), w: 500 } };
    controller.applyTool();
    assert.equal(controller.placing, placing);
    assert.deepEqual([placing.type.w, placing.inside, placing.client], [500, true, { x: 60, y: 70 }]);
    assert.deepEqual(controller.calls, [['frame']]);
    controller.applyTool();
    assert.deepEqual(controller.calls, [['frame']]);
    controller.options = { ...controller.options, placingItem: paletteItem('other') };
    controller.applyTool();
    assert.notEqual(controller.placing, placing);
    assert.equal(controller.placing.type.item.id, 'other');
});

test('a double-click that placed with its first press does nothing more', (t) => {
    const controller = placingController({ tool: 'place', placingType: 'server' });
    withGlobals(t, { document: { elementFromPoint: () => ({ closest: () => null }) } });
    const clicks = [];
    Object.assign(controller, {
        touches: new Map(),
        placedBefore: false,
        view: { x: 0, y: 0, zoom: 1 },
        hideReason() { },
        foldGesture() { },
        pressTarget: () => ({ kind: 'background' }),
        notifyClick: (press, twice) => clicks.push(twice),
    });
    controller.root.setPointerCapture = () => { };
    const at = { clientX: 60, clientY: 70, button: 0, pointerType: 'mouse', pointerId: 1, target: { closest: () => null } };
    const press = () => { controller.onPointerDown(at); controller.press = null; };
    controller.applyTool();
    controller.onPointerDown(at);
    controller.place(at, controller.press);
    controller.press = null;
    press();
    controller.onDoubleClick(at);
    assert.deepEqual(clicks, []);
    press();
    press();
    controller.onDoubleClick(at);
    assert.deepEqual(clicks, [true]);
});

function pastingController(command = {}, options = {}) {
    const { controller } = receivingController({ externalPaste: true, ...options });
    const paste = { name: 'Paste', keys: ['Ctrl+V'], enabled: true, usesPasteEvent: true, ...command };
    Object.assign(controller, {
        ran: [],
        copies: 0,
        size: { width: 400, height: 200 },
        afterAnswer() { },
        runCommand(...args) { controller.ran.push(args); },
        targetAt(point) { controller.at = point; return { kind: 'element', id: 'a' }; },
    });
    controller.setCommands([paste]);
    const event = (extra = {}, data = { 'text/plain': 'hello', 'text/html': '<b>hello</b>' }) => {
        const result = { target: controller.sink, defaultPrevented: false, clipboardData: { files: [], getData: (type) => data[type] ?? '' }, preventDefault() { result.prevented = true; }, ...extra };
        return result;
    };
    return { controller, event, paste };
}

test('the paste event of the browser runs the paste command with its data', () => {
    const { controller, event, paste } = pastingController();
    const pasted = event();
    controller.onPaste(pasted);
    assert.equal(pasted.prevented, true);
    assert.deepEqual(controller.ran, [[paste, null, { files: [], text: 'hello', url: null, html: '<b>hello</b>' }]]);
});

test('the paste event is left to fields, to other handlers and to a command that does not use it', () => {
    const field = { inside: true, closest: () => ({}) };
    for (const [command, extra] of [[{ usesPasteEvent: false }, {}], [{ enabled: false }, {}], [{ keys: ['Ctrl+B'] }, {}], [{}, { defaultPrevented: true }], [{}, { target: field }]]) {
        const { controller, event } = pastingController(command);
        const pasted = event(extra);
        controller.onPaste(pasted);
        assert.deepEqual([pasted.prevented, controller.ran], [undefined, []]);
    }
    for (const name of ['picker', 'bar']) {
        const { controller, event } = pastingController();
        controller[name] = { element: { contains: () => true } };
        const pasted = event();
        controller.onPaste(pasted);
        assert.deepEqual([pasted.prevented, controller.ran], [undefined, []], name);
    }
});

test('the paste event sent to the page belongs to the view with the focus', (t) => {
    const { controller, event } = pastingController();
    const page = { closest: () => null };
    withGlobals(t, { document: { activeElement: controller.root } });
    controller.root.contains = (target) => (target === controller.root) || (target?.inside === true);
    controller.root.closest = () => null;
    const pasted = event({ target: page });
    controller.onPaste(pasted);
    assert.deepEqual([pasted.prevented, controller.ran.length], [true, 1]);
    for (const focused of [page, null, { inside: true, closest: () => ({}) }]) {
        document.activeElement = focused;
        const other = event({ target: page });
        controller.onPaste(other);
        assert.deepEqual([other.prevented, controller.ran.length], [undefined, 1]);
    }
});

test('the paste event during a drag or while an answer is awaited pastes nothing', () => {
    for (const name of ['drag', 'pan', 'pinch', 'external', 'waiting']) {
        const { controller, event } = pastingController();
        controller[name] = {};
        const pasted = event();
        controller.onPaste(pasted);
        assert.deepEqual([pasted.prevented, controller.ran], [true, []], name);
    }
});

test('the paste key is left to the browser only for a command that uses the paste event', () => {
    for (const [command, code, key, prevented, ran] of [[{}, 'KeyV', 'v', undefined, 0], [{ usesPasteEvent: false }, 'KeyV', 'v', true, 1], [{ keys: ['Ctrl+V', 'Ctrl+B'] }, 'KeyB', 'b', true, 1]]) {
        const { controller } = pastingController(command);
        Object.assign(controller, { updateModifiers() { }, flushNudge() { }, isTyping: () => false, leavesAtEnd: () => false, inFlight: new Set() });
        const event = { target: controller.sink, code, key, ctrlKey: true, metaKey: false, altKey: false, shiftKey: false, keyCode: 0, preventDefault() { event.prevented = true; } };
        controller.onKeyDown(event);
        assert.deepEqual([event.prevented, controller.ran.length], [prevented, ran], code);
    }
});

test('the key of paste in place never becomes a paste of the browser', () => {
    for (const [enabled, ran] of [[true, 1], [false, 0]]) {
        const { controller, paste } = pastingController();
        controller.setCommands([paste, { name: 'PasteInPlace', keys: ['Ctrl+Shift+V'], enabled }]);
        Object.assign(controller, { busy: () => false, updateModifiers() { }, flushNudge() { }, isTyping: () => false, leavesAtEnd: () => false, inFlight: new Set() });
        const event = { target: controller.sink, code: 'KeyV', key: 'V', ctrlKey: true, metaKey: false, altKey: false, shiftKey: true, keyCode: 0, preventDefault() { event.prevented = true; } };
        controller.onKeyDown(event);
        assert.deepEqual([event.prevented, controller.ran.length], [true, ran]);
    }
});

test('a pasted copy is kept for the view with its number and its id', async (t) => {
    withGlobals(t, { DOMParser: fakeParser({ 'data-mussel-diagram': '{"nodes":[]}', 'data-mussel-copy': 'c1' }) });
    const { controller } = pastingController();
    controller.pasted = { files: [], text: 'Web', url: null, html: 'data-mussel-diagram' };
    assert.deepEqual(await controller.takePaste(null, null), ['1', 'c1']);
    assert.equal(controller.pasted, null);
    assert.equal(await controller.readExternal(1, null).text(), '{"nodes":[]}');
    assert.equal(controller.releaseExternal(1), true);
    assert.throws(() => controller.readExternal(1, null), /until the handler completes/);
    assert.deepEqual(controller.calls, []);
});

test('other pasted data goes to the app at the point of the paste', async () => {
    const { controller } = pastingController();
    controller.view = { x: 10, y: 20, zoom: 2 };
    const pasted = { files: [{ name: 'a.png', size: 3, type: 'image/png', lastModified: 9 }], text: null, url: null, html: '' };
    controller.pasted = pasted;
    assert.deepEqual(await controller.takePaste(30, 40), []);
    assert.deepEqual(controller.at, { x: 70, y: 100 });
    assert.deepEqual(controller.calls, [['OnExternalDataAsync', 1, true, ['a.png'], [3], ['image/png'], [9], false, null, 30, 40, 'a', 'zone']]);
    controller.pasted = pasted;
    await controller.takePaste(null, null);
    assert.deepEqual(controller.at, { x: 200, y: 100 });
    const silent = pastingController({}, { externalPaste: false }).controller;
    silent.pasted = pasted;
    assert.deepEqual([await silent.takePaste(30, 40), silent.calls], [[], []]);
});

test('a paste without the event reads the clipboard and says when the read is refused', async (t) => {
    const { controller } = pastingController();
    fakeClipboard(t, { read: async () => [{ types: ['text/plain'], getType: async () => new Blob(['hello']) }] });
    assert.deepEqual(await controller.takePaste(30, 40), []);
    assert.equal(controller.calls.length, 1);
    fakeClipboard(t, { read: async () => { throw new Error('denied'); } });
    assert.equal(await controller.takePaste(30, 40), null);
    fakeClipboard(t, undefined);
    assert.equal(await controller.takePaste(30, 40), null);
    assert.equal(controller.calls.length, 1);
});

test('the element under a pasted point is found only in the view', (t) => {
    const { controller } = receivingController();
    delete controller.underCover;
    let under = { inside: true };
    const seen = [];
    withGlobals(t, { document: { elementsFromPoint: (x, y) => { seen.push([x, y]); return [controller.cover, under].filter(Boolean); } } });
    controller.pressTarget = (event) => ({ kind: 'element', ...event });
    assert.deepEqual(controller.targetAt({ x: 30, y: 40 }), { kind: 'element', target: under, clientX: 40, clientY: 60 });
    assert.deepEqual(seen, [[40, 60]]);
    under = { inside: false };
    assert.deepEqual(controller.targetAt({ x: 30, y: 40 }), { kind: 'background' });
    under = null;
    assert.deepEqual(controller.targetAt({ x: 30, y: 40 }), { kind: 'background' });
});

function commandController(t) {
    const opened = [];
    fakeClipboard(t, { write: ([item]) => { opened.push(Object.keys(item.parts)); return Promise.all(Object.values(item.parts)); } });
    const controller = Object.create(DiagramController.prototype);
    const seen = [];
    Object.assign(controller, {
        opened,
        seen,
        table: { version: 1 },
        selection: new Set(),
        selectionSends: 0,
        selectionsInFlight: new Set(),
        selectionNumber: 0,
        sentSelection: new Set(),
        commandsInFlight: new Set(),
        commandChain: Promise.resolve(),
        copies: 0,
        answerLimit: 1000,
        pointerInView: () => null,
        whenIdle: async () => { },
        exports: new Map(),
        dotnet: { invokeMethodAsync: async (...args) => { seen.push([args[1], controller.pasted, controller.copyWrite]); await controller.answer?.(); } },
    });
    controller.commandNames = new Map([['Copy', { enabled: true }], ['Paste', { enabled: true }], ['Cut', { enabled: false }]]);
    return controller;
}

test('a copy opens its write when the key is pressed and the view fills it', async (t) => {
    const controller = commandController(t);
    let wrote = null;
    controller.answer = async () => { wrote = await controller.writeClipboard('<b>1</b>', 'one'); };
    controller.runCommand({ name: 'Copy', writesClipboard: true });
    assert.deepEqual(controller.opened, [['text/html', 'text/plain']]);
    await controller.commandChain;
    assert.deepEqual([wrote, controller.opened.length, controller.copyWrite], [true, 1, null]);
    await controller.writeClipboard('<b>2</b>', 'two');
    assert.equal(controller.opened.length, 2);
});

test('a copy that writes nothing or does not run gives up its write', async (t) => {
    const controller = commandController(t);
    for (const name of ['Copy', 'Cut']) {
        const outcome = Promise.withResolvers();
        navigator.clipboard.write = ([item]) => Promise.all(Object.values(item.parts)).then(() => outcome.resolve('written'), () => outcome.resolve('dropped'));
        controller.runCommand({ name, writesClipboard: true });
        await controller.commandChain;
        assert.equal(await outcome.promise, 'dropped', name);
    }
    assert.deepEqual(controller.seen.map(([name]) => name), ['Copy']);
});

test('the data of a paste belongs to its own command', async (t) => {
    const controller = commandController(t);
    const pasted = { files: [], text: 'one', url: null, html: '' };
    controller.runCommand({ name: 'Paste' }, null, pasted);
    controller.runCommand({ name: 'Paste' });
    await controller.commandChain;
    assert.deepEqual(controller.seen, [['Paste', pasted, null], ['Paste', null, null]]);
    assert.deepEqual(controller.opened, []);
});

test('a paste pressed before the copy is written takes the copy of the view', async (t) => {
    const controller = commandController(t);
    const { paste, event } = pastingController();
    Object.assign(controller, { options: {}, root: { contains: () => true }, sink: event().target });
    controller.setCommands([paste, { name: 'Copy', keys: ['Ctrl+C'], enabled: true, writesClipboard: true }]);
    const taken = [];
    controller.answer = async () => { taken.push(controller.pasted ? await controller.takePaste(null, null) : await controller.writeClipboard('<b>1</b>', 'one')); };
    controller.runCommand(controller.commandFor('Copy'));
    controller.onPaste(event());
    await controller.commandChain;
    assert.deepEqual(taken, [true, null]);
    controller.onPaste(event());
    await controller.commandChain;
    assert.deepEqual([taken[2], controller.copies], [[], 0]);
});

test('an exported image is copied and let go', async (t) => {
    const controller = commandController(t);
    controller.exports.set(3, { blob: new Blob(['png']) });
    assert.equal(await controller.copyExport(3), true);
    assert.deepEqual([controller.opened, controller.exports.size], [[['image/png']], 0]);
    fakeClipboard(t, undefined);
    assert.equal(controller.copyExport(4), false);
    assert.equal(controller.writeClipboard('', ''), false);
});

test('an element drawn again while its selection is sent gets its mark back', async () => {
    const node = () => ({ ...fakeElement([]), isConnected: true, hasAttribute(name) { return this.attributes.has(name); } });
    const controller = Object.create(DiagramController.prototype);
    const former = node();
    let drawn = former;
    const observer = { observing: false, observe() { this.observing = true; }, disconnect() { this.observing = false; } };
    Object.assign(controller, {
        table: { boxes: new Map([['a', {}]]), links: new Map() },
        selection: new Set(['a']),
        marked: new Map(),
        watchingDrawn: false,
        drawnObserver: observer,
        selectionNumber: 0,
        selectionSends: 0,
        inFlight: new Set(),
        selectionsInFlight: new Set(),
        element: () => drawn,
        drawSelection() { this.markSelection(); },
        flushNudge() { },
        syncSink() { },
        flushTyped() { },
        sink: { value: '' },
        dotnet: {
            invokeMethodAsync: async (name, ids) => {
                await Promise.resolve();
                if (ids.length === 0) {
                    former.isConnected = false;
                    drawn = null;
                    return;
                }
                drawn = node();
                if (observer.observing) {
                    controller.markSelection();
                }
            },
        },
    });
    controller.markSelection();
    controller.setSelection([]);
    controller.setSelection(['a']);
    await Promise.all(controller.selectionsInFlight);
    await Promise.resolve();
    assert.notEqual(drawn, former);
    assert.equal(drawn.hasAttribute('data-selected'), true);
    assert.equal(controller.watchingDrawn, false);
});
