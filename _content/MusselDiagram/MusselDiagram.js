const SVG_NS = 'http://www.w3.org/2000/svg';
const XML_NS = 'http://www.w3.org/XML/1998/namespace';
const LINE_HEIGHT = 1.2;
const ELLIPSIS = '…';
const NO_LINE_START = new Set([
    0x3001, 0x3002, 0xFF0C, 0xFF0E, 0x002C, 0x002E, 0x003A, 0x003B, 0x0021, 0x003F, 0x0029, 0x005D,
    0x007D, 0x300D, 0x300F, 0xFF09, 0x3011, 0x3009, 0x300B, 0x3015, 0xFF5D, 0x30FB, 0x30FC, 0x2026,
    0x2025, 0xFF01, 0xFF1F, 0xFF1A, 0xFF1B, 0xFF3D, 0x201D, 0x2019, 0x3041, 0x3043, 0x3045, 0x3047,
    0x3049, 0x3063, 0x3083, 0x3085, 0x3087, 0x308E, 0x30A1, 0x30A3, 0x30A5, 0x30A7, 0x30A9, 0x30C3,
    0x30E3, 0x30E5, 0x30E7, 0x30EE, 0x30F5, 0x30F6,
].map((code) => String.fromCharCode(code)));
const NO_LINE_END = new Set([
    0x0028, 0x005B, 0x007B, 0x300C, 0x300E, 0xFF08, 0x3010, 0x3008, 0x300A, 0x3014, 0xFF5B, 0xFF3B, 0x201C, 0x2018,
].map((code) => String.fromCharCode(code)));
const LABEL_ATTRIBUTES = ['data-label', 'data-width', 'data-lines', 'data-keep', 'data-valign', 'data-stack', 'style', 'x'];
const FIT_ATTRIBUTES = ['data-fit', 'data-size', 'data-type'];
const DRAWN_ATTRIBUTES = ['transform', 'd'];
const WRITTEN_MARK = ' ';
const NBSP = String.fromCharCode(0xA0);
const CURVE_STEPS = 24;
const LINK_LABEL_PADDING = 2;
const LABEL_PADDING = 6;
const LINK_LABEL_GAP = 2;
const LINK_EDITOR_WIDTH = 80;
const FIT_MESSAGE_LENGTH = 8000;
const FIT_NUMBERS_LENGTH = 24;

const segmenters = new Map();

function segmentsOf(text, granularity) {
    if ((typeof Intl === 'undefined') || (typeof Intl.Segmenter !== 'function')) {
        return granularity === 'word' ? text.split(/(\s+)/).filter((s) => s.length > 0) : [...text];
    }
    let segmenter = segmenters.get(granularity);
    if (!segmenter) {
        segmenter = new Intl.Segmenter(undefined, { granularity });
        segmenters.set(granularity, segmenter);
    }
    return [...segmenter.segment(text)].map((s) => s.segment);
}

function isSpace(text) {
    return /^\s+$/.test(text);
}

function joinKept(segments, keep) {
    const units = [];
    for (let i = 0; i < segments.length; i++) {
        const last = units[units.length - 1];
        const segment = segments[i];
        const next = segments[i + 1];
        if (last && isSpace(segment) && (next !== undefined) && !isSpace(next) && (segment.includes(NBSP) || keep.has(last.parts ? last.parts[last.parts.length - 1] : last.text))) {
            last.parts = [...(last.parts ?? [last.text]), segment, next];
            last.text += segment + next;
            i++;
            continue;
        }
        units.push({ text: segment });
    }
    return units;
}

function splitOpening(line) {
    const graphemes = segmentsOf(line.trimEnd(), 'grapheme');
    let end = graphemes.length;
    while ((end > 1) && NO_LINE_END.has(graphemes[end - 1])) {
        end--;
    }
    return [graphemes.slice(0, end).join('').trimEnd(), graphemes.slice(end).join('')];
}

function wrapParagraph(text, width, measure, lines, keep) {
    let line = '';
    const push = () => {
        lines.push(line.trimEnd());
        line = '';
    };
    const breakLine = () => {
        const [head, tail] = splitOpening(line);
        lines.push(head);
        line = tail;
    };
    const units = joinKept(segmentsOf(text, 'word'), keep);
    for (let i = 0; i < units.length; i++) {
        const segment = units[i].text;
        if ((line === '') && isSpace(segment)) {
            continue;
        }
        const candidate = line + segment;
        if (measure(candidate.trimEnd()) <= width) {
            line = candidate;
            continue;
        }
        if (units[i].parts && (measure(segment) > width)) {
            units.splice(i + 1, 0, ...units[i].parts.map((part) => ({ text: part })));
            continue;
        }
        if ((line !== '') && NO_LINE_START.has(segment[0])) {
            line = candidate;
            continue;
        }
        if (line !== '') {
            breakLine();
            if ((line === '') && isSpace(segment)) {
                continue;
            }
        }
        if (measure(line + segment) <= width) {
            line += segment;
            continue;
        }
        for (const grapheme of segmentsOf(segment, 'grapheme')) {
            const next = line + grapheme;
            if ((line !== '') && (measure(next) > width) && !NO_LINE_START.has(grapheme)) {
                breakLine();
                line += grapheme;
            } else {
                line = next;
            }
        }
    }
    push();
}

function fitWithEllipsis(line, width, measure) {
    let graphemes = segmentsOf(line, 'grapheme');
    while ((graphemes.length > 0) && (measure(graphemes.join('') + ELLIPSIS) > width)) {
        graphemes = graphemes.slice(0, -1);
    }
    return graphemes.join('').trimEnd() + ELLIPSIS;
}

export function wrapLabel(text, width, maxLines, measure, keepWithNext = []) {
    const lines = [];
    const keep = new Set(keepWithNext);
    for (const paragraph of String(text).split(/\r?\n/)) {
        wrapParagraph(paragraph, width, measure, lines, keep);
    }
    if ((maxLines > 0) && (lines.length > maxLines)) {
        const kept = lines.slice(0, maxLines);
        kept[maxLines - 1] = fitWithEllipsis(kept[maxLines - 1], width, measure);
        return { lines: kept, truncated: true };
    }
    return { lines, truncated: false };
}

function linkLabelGroup(label) {
    const body = label.parentElement;
    return body?.classList?.contains('mussel-diagram-link-label-body') ? body.parentElement : null;
}

function linkLabelX(anchor, width) {
    return anchor === 'start' ? -width / 2 : (anchor === 'end' ? width / 2 : 0);
}

export function firstLineOffset(lineCount, verticalAlign) {
    if (verticalAlign === 'top') {
        return 0.8;
    }
    if (verticalAlign === 'bottom') {
        return -0.2 - ((lineCount - 1) * LINE_HEIGHT);
    }
    return 0.35 - (((lineCount - 1) * LINE_HEIGHT) / 2);
}

export function stackOffsets(labels) {
    const heights = labels.map((label) => label.lines * LINE_HEIGHT * label.size);
    const total = heights.reduce((sum, h) => sum + h, 0);
    let before = 0;
    return labels.map((label, i) => {
        const after = total - before - heights[i];
        const dy = label.valign === 'top'
            ? before + (0.8 * label.size)
            : (label.valign === 'bottom' ? -after - (0.2 * label.size) - ((label.lines - 1) * LINE_HEIGHT * label.size) : (-total / 2) + before + (0.95 * label.size));
        before += heights[i];
        return dy;
    });
}

function ceilSize(width, height) {
    return { width: Math.ceil(width), height: Math.ceil(height) };
}

function sameSize(size, saved, slack) {
    const [width, height] = saved.split(' ').map(Number);
    return (Math.abs(size.width - width) < slack + 0.5) && (Math.abs(size.height - height) < slack + 0.5);
}

export function fitMessages(sizes) {
    const messages = [];
    let length = Number.POSITIVE_INFINITY;
    for (const { id, slot, width, height } of sizes) {
        const added = id.length + (slot?.length ?? 0) + FIT_NUMBERS_LENGTH;
        if (length + added > FIT_MESSAGE_LENGTH) {
            messages.push({ ids: [], slots: [], widths: [], heights: [] });
            length = 0;
        }
        length += added;
        const message = messages[messages.length - 1];
        message.ids.push(id);
        message.slots.push(slot);
        message.widths.push(width);
        message.heights.push(height);
    }
    return messages;
}

export function contentSize(labels, padding, minWidth, minHeight) {
    const cells = new Map();
    for (const label of labels) {
        const key = `${label.row} ${label.column}`;
        const cell = cells.get(key) ?? { width: 0, height: 0 };
        cell.width = Math.max(cell.width, label.width);
        cell.height += label.height;
        cells.set(key, cell);
    }
    const at = (row, column) => cells.get(`${row} ${column}`) ?? { width: 0, height: 0 };
    const span = (start, middle, end) => (middle > 0 ? middle + (2 * Math.max(start, end)) : start + end);
    const rows = ['top', 'middle', 'bottom'];
    const columns = ['start', 'middle', 'end'];
    const width = Math.max(...rows.map((row) => span(...columns.map((column) => at(row, column).width))));
    const height = span(...rows.map((row) => Math.max(...columns.map((column) => at(row, column).height))));
    return ceilSize(Math.max(width + (2 * padding), minWidth ?? 0), Math.max(height + (2 * padding), minHeight ?? 0));
}

class LabelWriter {
    constructor(svg) {
        this.svg = svg;
        this.tooltips = true;
        this.context = document.createElement('canvas').getContext('2d');
        this.pending = new Set();
        this.fits = new Set();
        this.observer = new MutationObserver((records) => this.observe(records));
        this.observer.observe(svg, { subtree: true, childList: true, attributes: true, attributeFilter: [...LABEL_ATTRIBUTES, 'data-tangent', 'data-offset', ...FIT_ATTRIBUTES] });
        this.refresh = () => this.writeAll(true);
        document.fonts?.addEventListener('loadingdone', this.refresh);
        this.writeAll(false);
    }

    observe(records) {
        const groups = new Set();
        const emptied = new Set();
        for (const record of records) {
            if (record.type === 'attributes') {
                if (FIT_ATTRIBUTES.includes(record.attributeName)) {
                    this.fits.add(record.target);
                } else if (record.target.classList?.contains('mussel-diagram-label')) {
                    this.pending.add(record.target);
                } else if (record.target.classList?.contains('mussel-diagram-link-label')) {
                    groups.add(record.target);
                }
                continue;
            }
            for (const node of record.addedNodes) {
                if (node.nodeType !== Node.ELEMENT_NODE) {
                    continue;
                }
                if (node.hasAttribute('data-fit')) {
                    this.fits.add(node);
                }
                this.addFits(node);
                if (node.classList.contains('mussel-diagram-label')) {
                    this.pending.add(node);
                }
                for (const label of node.querySelectorAll('.mussel-diagram-label')) {
                    this.pending.add(label);
                }
            }
            for (const node of record.removedNodes) {
                if (node.nodeType !== Node.ELEMENT_NODE) {
                    continue;
                }
                if (node.classList.contains('mussel-diagram-link-label')) {
                    emptied.add(record.target);
                } else if (node.classList.contains('mussel-diagram-label')) {
                    this.fits.add(record.target);
                }
            }
        }
        for (const label of this.pending) {
            this.write(label, false);
        }
        this.pending.clear();
        for (const group of groups) {
            this.placeLink(group);
        }
        for (const link of emptied) {
            this.onLinkLabel?.(link.getAttribute?.('data-id'));
        }
        this.flushFits();
    }

    flush() {
        this.observe(this.observer.takeRecords());
    }

    writeAll(force) {
        for (const label of this.svg.querySelectorAll('.mussel-diagram-label')) {
            this.write(label, force);
        }
        this.checkAll();
    }

    checkAll() {
        this.addFits(this.svg);
        this.flushFits();
    }

    addFits(root) {
        for (const element of root.querySelectorAll('[data-fit]')) {
            this.fits.add(element);
        }
    }

    flushFits() {
        if ((this.fits.size === 0) || !this.onFit) {
            return;
        }
        const elements = [...this.fits];
        this.fits.clear();
        this.onFit(elements);
    }

    measure(label, text) {
        const { lines, measure, size } = this.wrap(label, text);
        return { width: Math.max(0, ...lines.map((line) => measure(line))), height: lines.length * LINE_HEIGHT * size };
    }

    wrap(label, text) {
        const style = getComputedStyle(label);
        const font = `${style.fontStyle} ${style.fontWeight} ${style.fontSize} ${style.fontFamily}`;
        const measure = (value) => {
            this.context.font = font;
            return this.context.measureText(value).width;
        };
        const width = Number(label.getAttribute('data-width')) || Number.POSITIVE_INFINITY;
        const maxLines = Number(label.getAttribute('data-lines')) || 0;
        const keep = (label.getAttribute('data-keep') ?? '').split(' ').filter((word) => word.length > 0);
        return { ...wrapLabel(text, width, maxLines, measure, keep), measure, size: parseFloat(style.fontSize) || 12 };
    }

    write(label, force) {
        const key = LABEL_ATTRIBUTES.map((name) => label.getAttribute(name)).join('\u0001');
        if (!force && (label.musselLabelKey === key) && label.hasChildNodes()) {
            return;
        }
        label.musselLabelKey = key;
        const text = label.getAttribute('data-label') ?? '';
        const { lines, truncated, measure, size } = this.wrap(label, text);
        const group = linkLabelGroup(label);
        const lineWidth = group || label.hasAttribute('data-size') ? Math.max(0, ...lines.map((line) => measure(line))) : 0;
        const x = group ? formatNumber(linkLabelX(label.getAttribute('text-anchor'), lineWidth)) : (label.getAttribute('x') ?? '0');
        const first = firstLineOffset(lines.length, label.getAttribute('data-valign'));
        const nodes = lines.map((line, i) => {
            const span = document.createElementNS(SVG_NS, 'tspan');
            span.setAttribute('x', x);
            span.setAttribute('dy', `${i === 0 ? first : LINE_HEIGHT}em`);
            span.textContent = line;
            return span;
        });
        if (truncated && this.tooltips && !label.parentElement?.querySelector(':scope > title')) {
            const title = document.createElementNS(SVG_NS, 'title');
            title.textContent = text;
            nodes.unshift(title);
        }
        label.replaceChildren(...nodes);
        label.musselLines = lines.length;
        label.musselFontSize = size;
        label.musselWidth = lineWidth;
        if (label.hasAttribute('data-stack')) {
            this.stack(label);
        }
        if (group) {
            this.placeLink(group);
        }
        if (label.hasAttribute('data-size')) {
            this.fits.add(label);
        }
        if (label.parentElement?.hasAttribute('data-fit')) {
            this.fits.add(label.parentElement);
        }
    }

    placeLink(group) {
        const body = group.querySelector(':scope > .mussel-diagram-link-label-body');
        const members = [...(body?.children ?? [])].filter((e) => e.classList?.contains('mussel-diagram-label'));
        if ((members.length === 0) || members.some((m) => m.musselLines === undefined)) {
            return;
        }
        const box = {
            w: Math.max(...members.map((m) => m.musselWidth ?? 0)) + (LINK_LABEL_PADDING * 2),
            h: members.reduce((sum, m) => sum + (m.musselLines * LINE_HEIGHT * m.musselFontSize), 0) + (LINK_LABEL_PADDING * 2),
        };
        group.musselBox = box;
        const background = body.querySelector(':scope > .mussel-diagram-link-label-background');
        if (background) {
            background.setAttribute('x', formatNumber(-box.w / 2));
            background.setAttribute('y', formatNumber(-box.h / 2));
            background.setAttribute('width', formatNumber(box.w));
            background.setAttribute('height', formatNumber(box.h));
        }
        if (group.hasAttribute('data-offset')) {
            const [x, y] = group.getAttribute('data-offset').split(' ').map(Number);
            body.setAttribute('transform', linkLabelTransform({ x: x || 0, y: y || 0 }));
        } else {
            const [tx, ty] = (group.getAttribute('data-tangent') ?? '').split(' ').map(Number);
            body.setAttribute('transform', linkLabelTransform(linkLabelOffset(group.getAttribute('data-placement'), group.getAttribute('data-side'), tx || 0, ty || 0, box.w, box.h)));
        }
        if ((group.getAttribute('data-placement') === 'middle') && !group.hasAttribute('data-side')) {
            this.onLinkLabel?.(group.parentElement?.getAttribute('data-id'));
        }
    }

    stack(label) {
        const name = label.getAttribute('data-stack');
        const members = [...(label.parentElement?.children ?? [])].filter((e) => e.classList?.contains('mussel-diagram-label') && (e.getAttribute('data-stack') === name));
        if (members.some((m) => m.musselLines === undefined)) {
            return;
        }
        const offsets = stackOffsets(members.map((m) => ({ lines: m.musselLines, size: m.musselFontSize, valign: m.getAttribute('data-valign') })));
        members.forEach((member, i) => member.querySelector(':scope > tspan')?.setAttribute('dy', `${formatNumber(offsets[i])}px`));
    }

    dispose() {
        this.observer.disconnect();
        document.fonts?.removeEventListener('loadingdone', this.refresh);
    }
}

const BADGE_SIZE = 16;
const BADGE_GAP = 4;

export function linkBadgeStart(total, labelWidth) {
    return labelWidth > 0 ? (labelWidth / 2) + BADGE_GAP : -total / 2;
}

class BadgeWriter {
    constructor(layer, onWrite) {
        this.layer = layer;
        this.onWrite = onWrite;
        this.context = document.createElement('canvas').getContext('2d');
        this.observer = new MutationObserver((records) => this.observe(records));
        this.observer.observe(layer, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['data-w', 'data-h', 'data-clickable'] });
        this.refresh = () => {
            this.writeAll();
            this.onWrite();
        };
        document.fonts?.addEventListener('loadingdone', this.refresh);
        this.writeAll();
    }

    observe(records) {
        const sets = new Set();
        for (const record of records) {
            const target = record.target.nodeType === Node.ELEMENT_NODE ? record.target : record.target.parentElement;
            const set = target?.closest?.('.mussel-diagram-badge-set');
            if (set) {
                sets.add(set);
            }
            for (const node of record.addedNodes) {
                if ((node.nodeType === Node.ELEMENT_NODE) && node.classList.contains('mussel-diagram-badge-set')) {
                    sets.add(node);
                }
            }
        }
        for (const set of sets) {
            if (set.isConnected) {
                this.write(set);
            }
        }
        this.onWrite();
    }

    writeAll() {
        for (const set of this.layer.querySelectorAll(':scope > .mussel-diagram-badge-set')) {
            this.write(set);
        }
    }

    write(set) {
        const w = Number(set.getAttribute('data-w')) || 0;
        const h = Number(set.getAttribute('data-h')) || 0;
        const link = set.hasAttribute('data-link');
        const corners = new Map();
        for (const badge of set.querySelectorAll(':scope > .mussel-diagram-badge')) {
            const corner = link ? 'link' : (badge.getAttribute('data-corner') ?? 'top-right');
            let list = corners.get(corner);
            if (!list) {
                list = [];
                corners.set(corner, list);
            }
            list.push({ badge, width: this.size(badge) });
        }
        for (const [corner, list] of corners) {
            const total = list.reduce((sum, item) => sum + item.width, 0) + (BADGE_GAP * (list.length - 1));
            const right = corner.endsWith('right');
            const y = corner.startsWith('bottom') ? h : 0;
            let x = corner === 'link' ? linkBadgeStart(total, this.labelWidth(set)) : (right ? w + (BADGE_SIZE / 2) : -(BADGE_SIZE / 2));
            for (const item of list) {
                const left = right ? x - item.width : x;
                item.badge.setAttribute('transform', `translate(${formatNumber(left)},${formatNumber(y)})`);
                x = right ? left - BADGE_GAP : left + item.width + BADGE_GAP;
            }
        }
    }

    writeFor(id) {
        const set = id ? this.layer.querySelector(`:scope > .mussel-diagram-badge-set[data-for="${CSS.escape(id)}"]`) : null;
        if (set) {
            this.write(set);
        }
    }

    labelWidth(set) {
        const id = set.getAttribute('data-for');
        const link = id ? this.layer.ownerSVGElement?.querySelector(`.mussel-diagram-links > [data-id="${CSS.escape(id)}"]`) : null;
        return link?.querySelector(':scope > .mussel-diagram-link-label[data-placement="middle"]:not([data-side])')?.musselBox?.w ?? 0;
    }

    size(badge) {
        const text = badge.querySelector(':scope > .mussel-diagram-badge-text');
        let width = BADGE_SIZE;
        if (text) {
            const style = getComputedStyle(text);
            this.context.font = `${style.fontStyle} ${style.fontWeight} ${style.fontSize} ${style.fontFamily}`;
            const start = Number(text.getAttribute('x')) || 4;
            width = Math.max(BADGE_SIZE, Math.ceil(start + this.context.measureText(text.textContent ?? '').width + 4));
        }
        badge.querySelector(':scope > .mussel-diagram-badge-frame')?.setAttribute('width', String(width));
        return width;
    }

    dispose() {
        this.observer.disconnect();
        document.fonts?.removeEventListener('loadingdone', this.refresh);
    }
}

const SETTLE_DELAY = 180;
const GLIDE_WAIT = 100;
const WHEEL_ZOOM_RATE = 0.0015;
const MOUSE_THRESHOLD = 4;
const TOUCH_THRESHOLD = 8;
const LONG_PRESS_DELAY = 400;
const LATE_MOVE_WAIT = 100;
const REASON_DURATION = 3000;
const RETURN_DURATION = 200;
const ANSWER_LIMIT = 60000;
const ALL_REJECTIONS = 2147483647;
const SELECTION_PADDING = 4;
const HANDLE_SIZE = 8;
const PORT_RADIUS = 4;
const MARKER_LENGTH = 10;
const ANGLES = [[1, 0], [0, 1], [1, 1], [1, -1]];
const CORNER_INSET = MARKER_LENGTH / 2;
const OUTLINE_SLACK = 0.001;
const LANE_SPACING = 10;
const SELF_LINK_DISTANCE = 16;
const ROUTE_SLACK = 0.01;
const ROUTE_LEAST = MARKER_LENGTH - ROUTE_SLACK;
const ROUTE_LIMIT = 200;
const ROUTE_TOLERANCE = 5;
const SEGMENT_LENGTH = 14;
const SEGMENT_WIDTH = 6;
const SEGMENT_MARGIN = 15;
const SEGMENT_GAP = 2;
const ARROW_DELAY = 140;
const ARROW_SWITCH_DELAY = 500;
const ARROW_OFFSET = 16;
const ARROW_SIZE = 7;
const COLLAPSE_SIZE = 16;
const BUTTON_SIZE = 20;
const BUTTON_KINDS = new Set(['badge', 'collapse', 'button']);
const BAR_GAP = 32;
const BAR_MARGIN = 8;
const KEY_MENU_WINDOW = 1000;
const ATTACH_DISTANCE = 16;
const EDGE_ZONE = 40;
const EDGE_SPEED = 16;
const GRID_MINIMUM = 8;
const PAGE_MINIMUM = 4;
const MIN_SIZE = 10;
const NO_SNAP = Object.freeze({ delta: 0, line: null });
const NO_GRASP = JSON.stringify([[], []]);
const MAX_CURVE_REACH = 1e12;
const ROUTE_RANGE = 2e12;
const GUIDE_EPSILON = 0.01;
const GRID_EPSILON = 1e-6;
const KEY_MOVE_DELAY = 400;
const KEY_MOVE_LARGE = 5;
const KEY_MOVE_PIXELS = 10;
const ELEMENT_SELECTOR = '.mussel-diagram-node, .mussel-diagram-group, .mussel-diagram-link';
const INPUT_SELECTOR = 'input, textarea, select, button, [contenteditable]:not([contenteditable="false" i])';
const TEXT_SELECTOR = 'input, textarea, [contenteditable]:not([contenteditable="false" i])';
const TEXT_INPUT_TYPES = new Set(['text', 'search', 'url', 'tel', 'email', 'password', 'number']);
const NO_DRAG_SELECTOR = `${INPUT_SELECTOR}, .mussel-diagram-nodrag`;
const HANDLES = ['nw', 'n', 'ne', 'e', 'se', 's', 'sw', 'w'];
const SIDES = ['top', 'right', 'bottom', 'left'];
const OPPOSITE_SIDES = { top: 'bottom', right: 'left', bottom: 'top', left: 'right' };
const DEFAULT_LINK_TYPE = { allowSelf: false, allowDuplicate: false, allowCrossParent: true, allowCycles: true, form: 'orthogonal', stub: 20, sourceCut: 0, targetCut: 10 };
const TYPING_KEYS = new Set(['Ctrl+Z', 'Ctrl+Y', 'Ctrl+Shift+Z', 'Ctrl+A', 'Ctrl+C', 'Ctrl+X', 'Ctrl+V']);
const ARROW_KEYS = new Set(['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown']);
const SCROLL_KEYS = new Set(['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'PageUp', 'PageDown', 'Home', 'End', 'Ctrl+Home', 'Ctrl+End', 'Space', 'Shift+Space']);
const MAC_SCROLL_KEYS = new Set(['Alt+ArrowUp', 'Alt+ArrowDown', 'Ctrl+ArrowUp', 'Ctrl+ArrowDown']);
const KEY_MOVES = new Map([
    ['MoveLeft', { x: -1, y: 0, size: 'step' }],
    ['MoveRight', { x: 1, y: 0, size: 'step' }],
    ['MoveUp', { x: 0, y: -1, size: 'step' }],
    ['MoveDown', { x: 0, y: 1, size: 'step' }],
    ['MoveLeftLarge', { x: -1, y: 0, size: 'large' }],
    ['MoveRightLarge', { x: 1, y: 0, size: 'large' }],
    ['MoveUpLarge', { x: 0, y: -1, size: 'large' }],
    ['MoveDownLarge', { x: 0, y: 1, size: 'large' }],
    ['MoveLeftByPixel', { x: -1, y: 0, size: 'pixel' }],
    ['MoveRightByPixel', { x: 1, y: 0, size: 'pixel' }],
    ['MoveUpByPixel', { x: 0, y: -1, size: 'pixel' }],
    ['MoveDownByPixel', { x: 0, y: 1, size: 'pixel' }],
]);
const KEY_SELECTS = new Set(['SelectNext', 'SelectPrevious', 'SelectLeft', 'SelectRight', 'SelectUp', 'SelectDown', 'SelectParent', 'SelectFirstChild', 'SelectPreviousSibling', 'SelectNextSibling']);
const VIEW_COMMANDS = new Set(['ZoomIn', 'ZoomOut', 'ResetZoom', 'ZoomToFit', 'ZoomToSelection']);
const SELECT_DIRECTIONS = new Map([['SelectLeft', 'left'], ['SelectRight', 'right'], ['SelectUp', 'up'], ['SelectDown', 'down']]);
const READING_ROW = 100;
const READING_ANGLE = 20;
const NEIGHBOR_TIE = 0.1;
const NEIGHBOR_SIDEWAYS = 1.5;
const REVEAL_MARGIN = 40;
const COMPOSITION_ENTER_GUARD = 30;
const REVEAL_EPSILON = 0.01;
const ZOOM_STEP = 1.2;
const MIN_GRID_ZOOM = 0.05;
const MINIMAP_MARGIN = 4;
const MINIMAP_FRAME = 2;
const SCROLL_BAR_MARGIN = 2;
const SCROLL_BAR_CORNER = 12;
const SCROLL_BAR_MINIMUM = 24;
const ASCII_TEXT = /^[\x00-\x7F]*$/;
const WHITE_SPACE = /[\t-\r \x85\xa0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000]/;
const controllers = new WeakMap();
const minimaps = new WeakMap();

function upperText(text) {
    if (ASCII_TEXT.test(text)) {
        return text.toUpperCase();
    }
    return Array.from(text, (letter) => {
        const upper = letter.toUpperCase();
        return upper.length === letter.length ? upper : letter;
    }).join('');
}

function trimText(text) {
    let start = 0;
    let end = text.length;
    while ((start < end) && WHITE_SPACE.test(text[start])) {
        start++;
    }
    while ((end > start) && WHITE_SPACE.test(text[end - 1])) {
        end--;
    }
    return text.slice(start, end);
}

export function keyName(event, mac) {
    let key = event.key;
    let pressed = false;
    if (!key || ['Control', 'Shift', 'Alt', 'Meta', 'Unidentified', 'Process', 'Dead'].includes(key)) {
        return null;
    }
    const ctrl = mac ? event.metaKey : event.ctrlKey;
    if (mac ? event.ctrlKey : event.metaKey) {
        return null;
    }
    if ((key === '+') || (ctrl && (key === '='))) {
        key = 'Plus';
    } else if ((key === '-') || (ctrl && (key === '_'))) {
        key = 'Minus';
    } else if (key === ' ') {
        key = 'Space';
    } else if (key.length === 1) {
        if (event.altKey && /^Key[A-Z]$/.test(event.code ?? '')) {
            key = event.code.slice(3);
        } else if (event.altKey && /^Digit[0-9]$/.test(event.code ?? '')) {
            key = event.code.slice(5);
            pressed = true;
        } else {
            key = upperText(key);
        }
    }
    const parts = [];
    if (ctrl) {
        parts.push('Ctrl');
    }
    if (event.altKey) {
        parts.push('Alt');
    }
    if (event.shiftKey && (pressed || ((key.length === 1) && (key.toLowerCase() !== key.toUpperCase())) || ((key.length > 1) && (key !== 'Plus') && (key !== 'Minus')))) {
        parts.push('Shift');
    }
    parts.push(key);
    return parts.join('+');
}

export function commandKey(name) {
    return name.toLowerCase();
}

export function nextZoom(zoom, direction, minZoom, maxZoom) {
    let next = direction > 0 ? zoom * ZOOM_STEP : zoom / ZOOM_STEP;
    if (next >= MIN_GRID_ZOOM) {
        next = Math.round(next * 20) / 20;
        if (direction > 0 ? next <= zoom : next >= zoom) {
            next = (Math.round(zoom * 20) + direction) / 20;
        }
    }
    if (((zoom < 1) && (next > 1)) || ((zoom > 1) && (next < 1))) {
        next = 1;
    }
    return Math.min(Math.max(next, minZoom), maxZoom);
}

export function zoomAround(view, factor, point) {
    return {
        zoom: view.zoom * factor,
        x: point.x - ((point.x - view.x) * factor),
        y: point.y - ((point.y - view.y) * factor),
    };
}

export function composeView(view, gesture) {
    return gesture ? { zoom: view.zoom * gesture.k, x: (view.x * gesture.k) + gesture.x, y: (view.y * gesture.k) + gesture.y } : view;
}

export function glideView(from, to, progress) {
    const eased = 1 - ((1 - progress) ** 3);
    const between = (start, end) => start + ((end - start) * eased);
    return { zoom: between(from.zoom, to.zoom), x: between(from.x, to.x), y: between(from.y, to.y) };
}

export function limitFactor(zoom, factor, minZoom, maxZoom) {
    const target = Math.min(maxZoom, Math.max(minZoom, zoom * factor));
    return target / zoom;
}

export function fitView(bounds, width, height, margin, minZoom, maxZoom) {
    if ((bounds.width <= 0) || (bounds.height <= 0) || (width <= 0) || (height <= 0)) {
        return { zoom: 1, x: margin - bounds.x, y: margin - bounds.y };
    }
    const fit = Math.min((width - (margin * 2)) / bounds.width, (height - (margin * 2)) / bounds.height);
    const zoom = Math.min(maxZoom, Math.max(minZoom, fit < MIN_GRID_ZOOM ? fit : Math.floor(fit * 100) / 100));
    return {
        zoom,
        x: ((width - (bounds.width * zoom)) / 2) - (bounds.x * zoom),
        y: ((height - (bounds.height * zoom)) / 2) - (bounds.y * zoom),
    };
}

export function roundZoom(view, point, minZoom, maxZoom) {
    const rounded = view.zoom < MIN_GRID_ZOOM ? view.zoom : Math.round(view.zoom * 100) / 100;
    const zoom = Math.min(maxZoom, Math.max(minZoom, rounded));
    return zoomAround(view, zoom / view.zoom, point);
}

function sameBounds(a, b) {
    return (!a && !b) || (Boolean(a) && Boolean(b) && (a.x === b.x) && (a.y === b.y) && (a.width === b.width) && (a.height === b.height));
}

export function limitView(view, width, height, bounds) {
    if (!bounds) {
        return view;
    }
    const axis = (offset, size, start, length) => {
        const span = length * view.zoom;
        return span <= size
            ? ((size - span) / 2) - (start * view.zoom)
            : Math.min(-start * view.zoom, Math.max(size - ((start + length) * view.zoom), offset));
    };
    const x = axis(view.x, width, bounds.x, bounds.width);
    const y = axis(view.y, height, bounds.y, bounds.height);
    return (x === view.x) && (y === view.y) ? view : { ...view, x, y };
}

export function minimapBounds(extent, area) {
    const x = Math.min(extent.left, area.x);
    const y = Math.min(extent.top, area.y);
    return { x, y, w: Math.max(extent.right, area.x + area.w) - x, h: Math.max(extent.bottom, area.y + area.h) - y };
}

export function scrollBarSpan(start, length, from, size, track, zoom) {
    const hidden = length - size;
    if (!(hidden * zoom >= 0.5) || !(track > SCROLL_BAR_MINIMUM)) {
        return null;
    }
    const span = Math.max(SCROLL_BAR_MINIMUM, (track * size) / length);
    const scale = hidden / (track - span);
    return { offset: (from - start) / scale, length: span, scale };
}

export function fitMinimap(bounds, width, height) {
    const zoom = Math.min((width - (MINIMAP_MARGIN * 2)) / bounds.w, (height - (MINIMAP_MARGIN * 2)) / bounds.h);
    if (!(zoom > 0) || !Number.isFinite(zoom)) {
        return null;
    }
    return { zoom, x: ((width - (bounds.w * zoom)) / 2) - (bounds.x * zoom), y: ((height - (bounds.h * zoom)) / 2) - (bounds.y * zoom) };
}

export function minimapPaint(own, theme) {
    return { fill: own.fill ?? theme.fill, stroke: own.stroke === undefined ? theme.stroke : own.stroke };
}

export function wheelDelta(event, pageHeight) {
    const scale = event.deltaMode === 1 ? 16 : (event.deltaMode === 2 ? pageHeight : 1);
    return { x: event.deltaX * scale, y: event.deltaY * scale };
}

function shownSource(link) {
    return link.sourceBand ?? link.source;
}

function shownTarget(link) {
    return link.targetBand ?? link.target;
}

function drawnSource(link) {
    return link.sourceGroup ?? shownSource(link);
}

function drawnTarget(link) {
    return link.targetGroup ?? shownTarget(link);
}

function outermostGroup(table, id, holdsOther) {
    const above = table.ancestors(id);
    const count = above.findIndex(holdsOther);
    const groups = count < 0 ? above : above.slice(0, count);
    return (groups.length === 0) || ((groups.length === 1) && table.boxes.get(id)?.attachment) ? undefined : groups[groups.length - 1];
}

export function groupEnds(table, source, target) {
    const outermost = (id, other) => {
        const holders = new Set([other, ...table.ancestors(other)]);
        return outermostGroup(table, id, (group) => holders.has(group));
    };
    return { sourceGroup: outermost(source, target), targetGroup: outermost(target, source) };
}

function framedBy(overlay) {
    return [...(overlay.members ?? []), ...(overlay.bands ?? [])];
}

function framesOnly(overlay, ids) {
    const framed = [...framedBy(overlay), ...(overlay.hiddenFrames ?? [])];
    return (framed.length > 0) && framed.every((id) => ids.has(id));
}

export function elementBounds(table, ids) {
    const boxes = [];
    for (const id of ids) {
        const link = table.links.get(id);
        for (const point of pointsFrom(link?.route)) {
            boxes.push({ ...point, w: 0, h: 0 });
        }
        for (const part of link ? [shownSource(link), shownTarget(link)] : [id]) {
            const found = table.boxes.get(part);
            for (const member of found?.kind === 'overlay' ? framedBy(found) : [part]) {
                const inner = table.boxes.get(member);
                if (inner && (inner.kind !== 'overlay')) {
                    boxes.push(inner);
                }
            }
        }
    }
    if (boxes.length === 0) {
        return null;
    }
    const left = Math.min(...boxes.map((b) => b.x));
    const top = Math.min(...boxes.map((b) => b.y));
    return { x: left, y: top, width: Math.max(...boxes.map((b) => b.x + b.w)) - left, height: Math.max(...boxes.map((b) => b.y + b.h)) - top };
}

export function nearestOnFrame(frame, point) {
    const ratioX = frame.w > 0 ? Math.min(Math.max((point.x - frame.x) / frame.w, 0), 1) : 0.5;
    const ratioY = frame.h > 0 ? Math.min(Math.max((point.y - frame.y) / frame.h, 0), 1) : 0.5;
    const x = frame.x + (frame.w * ratioX);
    const y = frame.y + (frame.h * ratioY);
    let best = null;
    for (const option of [
        { side: 'top', ratio: ratioX, x, y: frame.y },
        { side: 'right', ratio: ratioY, x: frame.x + frame.w, y },
        { side: 'bottom', ratio: ratioX, x, y: frame.y + frame.h },
        { side: 'left', ratio: ratioY, x: frame.x, y },
    ]) {
        const distance = Math.hypot(point.x - option.x, point.y - option.y);
        if (!best || (distance < best.distance)) {
            best = { ...option, distance };
        }
    }
    return best;
}

export function previewBox(width, height) {
    let w = 18;
    let h = 12;
    if ((width > 0) && (height > 0) && Number.isFinite(width) && Number.isFinite(height)) {
        if ((width * 12) >= (height * 18)) {
            h = Math.max(18 * height / width, 2);
        } else {
            w = Math.max(12 * width / height, 2);
        }
    }
    return { x: 12 - (w / 2), y: 12 - (h / 2), w, h };
}

export function previewRadius(radius, width, height) {
    const box = previewBox(width, height);
    return limitRadius((radius ?? 0) * box.w / width, box.w, box.h);
}

function limitRadius(radius, width, height) {
    return Math.min(radius ?? 0, Math.min(width, height) / 2);
}

export function attachmentPoint(frame, side, ratio) {
    switch (side) {
        case 'top':
            return { x: frame.x + (frame.w * ratio), y: frame.y };
        case 'right':
            return { x: frame.x + frame.w, y: frame.y + (frame.h * ratio) };
        case 'bottom':
            return { x: frame.x + (frame.w * ratio), y: frame.y + frame.h };
        default:
            return { x: frame.x, y: frame.y + (frame.h * ratio) };
    }
}

export function isMenuKey(name) {
    return (name === 'ContextMenu') || (name === 'Shift+F10');
}

export function isTextField(target) {
    const field = target?.closest?.(TEXT_SELECTOR);
    return Boolean(field) && ((field.localName !== 'input') || TEXT_INPUT_TYPES.has(field.type));
}

export function scrollsPage(name, mac) {
    return SCROLL_KEYS.has(name) || (mac && MAC_SCROLL_KEYS.has(name));
}

export function screenRect(bounds, view, gesture) {
    const k = gesture?.k ?? 1;
    const x = gesture?.x ?? 0;
    const y = gesture?.y ?? 0;
    return {
        left: (((bounds.x * view.zoom) + view.x) * k) + x,
        top: (((bounds.y * view.zoom) + view.y) * k) + y,
        right: ((((bounds.x + bounds.w) * view.zoom) + view.x) * k) + x,
        bottom: ((((bounds.y + bounds.h) * view.zoom) + view.y) * k) + y,
    };
}

export function clipRect(rect, size) {
    const left = Math.max(0, rect.left);
    const top = Math.max(0, rect.top);
    const right = Math.min(size.width, rect.right);
    const bottom = Math.min(size.height, rect.bottom);
    return (left <= right) && (top <= bottom) ? { left, top, right, bottom } : null;
}

export function barPlacement(rect, width, height, size) {
    const left = Math.max(BAR_MARGIN, Math.min(((rect.left + rect.right) / 2) - (width / 2), size.width - width - BAR_MARGIN));
    const above = rect.top - BAR_GAP - height;
    if (above >= BAR_MARGIN) {
        return { left, top: above };
    }
    const below = rect.bottom + BAR_GAP;
    return { left, top: (below + height) <= (size.height - BAR_MARGIN) ? below : BAR_MARGIN };
}

export function wheelAction(event, options) {
    if (event.ctrlKey || event.altKey || ((options.wheelMode === 'zoom') && !event.shiftKey)) {
        return options.zoomEnabled ? 'zoom' : null;
    }
    return options.panEnabled ? 'pan' : null;
}

function portPosition(box, side, ratio, offset, along) {
    const fixed = (along ?? null) !== null;
    switch (side) {
        case 'top':
            return { x: box.x + (fixed ? along : box.w * ratio), y: box.y - offset };
        case 'right':
            return { x: box.x + box.w + offset, y: box.y + (fixed ? along : box.h * ratio) };
        case 'bottom':
            return { x: box.x + (fixed ? along : box.w * ratio), y: box.y + box.h + offset };
        default:
            return { x: box.x - offset, y: box.y + (fixed ? along : box.h * ratio) };
    }
}

function centerOf(box) {
    return { x: box.x + (box.w / 2), y: box.y + (box.h / 2) };
}

function contains(box, point) {
    return (point.x >= box.x) && (point.x <= box.x + box.w) && (point.y >= box.y) && (point.y <= box.y + box.h);
}

function covers(area, inner) {
    return (inner.x >= area.x) && (inner.y >= area.y) && (inner.x + inner.w <= area.x + area.w) && (inner.y + inner.h <= area.y + area.h);
}

function pointOfPort(box, port) {
    return portPosition(box, port.side, port.ratio, port.offset, port.along);
}

function referenceOf(box, port) {
    return port ? pointOfPort(box, port) : centerOf(box);
}

function sideToward(box, toward) {
    const center = centerOf(box);
    const dx = toward.x - center.x;
    const dy = toward.y - center.y;
    return (Math.abs(dx) * box.h) >= (Math.abs(dy) * box.w)
        ? (dx >= 0 ? 'right' : 'left')
        : (dy >= 0 ? 'bottom' : 'top');
}

function spanOf(from, size) {
    const inset = Math.min(CORNER_INSET, size / 2);
    return { from: from + inset, to: from + size - inset };
}

function sharedMiddle(a, b, grid) {
    const from = Math.max(a.from, b.from);
    const to = Math.min(a.to, b.to);
    if (from > to) {
        return null;
    }
    const whole = [a, b].some((span) => (span.from === from) && (span.to === to));
    return gridMiddle(from, to, whole ? 0 : grid);
}

function facingSides(source, target, grid) {
    if ((source.x + source.w <= target.x) || (target.x + target.w <= source.x)) {
        const along = sharedMiddle(spanOf(source.y, source.h), spanOf(target.y, target.h), grid);
        const sides = source.x + source.w <= target.x ? ['right', 'left'] : ['left', 'right'];
        return along === null ? null : { sides, along };
    }
    if ((source.y + source.h <= target.y) || (target.y + target.h <= source.y)) {
        const along = sharedMiddle(spanOf(source.x, source.w), spanOf(target.x, target.w), grid);
        const sides = source.y + source.h <= target.y ? ['bottom', 'top'] : ['top', 'bottom'];
        return along === null ? null : { sides, along };
    }
    return null;
}

function frameOf(box, port) {
    return port ? { ...pointOfPort(box, port), w: 0, h: 0 } : box;
}

function reachOf(box, from, to) {
    const edges = box.edges ?? [];
    const x = (from.x - box.x) / box.w;
    const y = (from.y - box.y) / box.h;
    const dx = (to.x - from.x) / box.w;
    const dy = (to.y - from.y) / box.h;
    let reach = null;
    for (let i = 0; i < edges.length; i += 4) {
        const before = ((edges[i] - x) * dy) - ((edges[i + 1] - y) * dx);
        const after = ((edges[i + 2] - x) * dy) - ((edges[i + 3] - y) * dx);
        if (before * after <= 0) {
            const ratio = before / (before - after);
            const px = edges[i] + ((edges[i + 2] - edges[i]) * ratio) - x;
            const py = edges[i + 1] + ((edges[i + 3] - edges[i + 1]) * ratio) - y;
            const distance = ((px * dx) + (py * dy)) / ((dx * dx) + (dy * dy));
            if (distance > -OUTLINE_SLACK) {
                reach = Math.max(reach ?? 0, distance);
            }
        }
    }
    return reach;
}

function depthOf(box, side, position) {
    const center = centerOf(box);
    const [offset, half, across] = isHorizontal(side) ? [position.y - center.y, box.h / 2, box.w / 2] : [position.x - center.x, box.w / 2, box.h / 2];
    const ratio = Math.min(Math.abs(offset) / half, 1);
    switch (box.outline) {
        case 'ellipse':
            return across - (across * Math.sqrt(1 - (ratio * ratio)));
        case 'diamond':
            return across * ratio;
        case 'path': {
            const length = across * (1 + ratio);
            return length * (1 - (reachOf(box, stepOut(position, side, -length), position) ?? 1));
        }
        default:
            return cornerDepth(limitRadius(box.radius, box.w, box.h), half - Math.min(Math.abs(offset), half));
    }
}

function cornerDepth(radius, distance) {
    return distance < radius ? radius - Math.sqrt((radius * radius) - ((radius - distance) * (radius - distance))) : 0;
}

function anchorAlong(box, port, side, along) {
    if (port) {
        return { ...pointOfPort(box, port), side: port.side, depth: 0 };
    }
    const position = isHorizontal(side) ? { x: side === 'left' ? box.x : box.x + box.w, y: along } : { x: along, y: side === 'top' ? box.y : box.y + box.h };
    return { ...position, side, depth: depthOf(box, side, position) };
}

function anchorAtMiddle(box, port, side) {
    const center = centerOf(box);
    return anchorAlong(box, port, side, isHorizontal(side) ? center.y : center.x);
}

function anchorToward(box, port, toward) {
    const side = sideToward(box, toward);
    return { ...anchorFrom(box, port, centerOf(box), toward, side), side: port?.side ?? side };
}

function anchorFrom(box, port, from, toward, side) {
    const reach = port ? 0 : exitReach(box, from, toward);
    if (!(reach > 0)) {
        return anchorAtMiddle(box, port, side);
    }
    const point = { x: from.x + ((toward.x - from.x) / reach), y: from.y + ((toward.y - from.y) / reach) };
    return { ...point, side: sideToward(box, point), depth: 0 };
}

function exitReach(box, from, toward) {
    const center = centerOf(box);
    const dx = (toward.x - from.x) / (box.w / 2);
    const dy = (toward.y - from.y) / (box.h / 2);
    const x = (from.x - center.x) / (box.w / 2);
    const y = (from.y - center.y) / (box.h / 2);
    const reach = Math.max(Math.abs(dx) / (1 - (Math.sign(dx) * x)), Math.abs(dy) / (1 - (Math.sign(dy) * y)));
    switch (box.outline) {
        case 'ellipse': {
            const inside = 1 - ((x * x) + (y * y));
            const along = (dx * x) + (dy * y);
            return (along + Math.sqrt((along * along) + (((dx * dx) + (dy * dy)) * inside))) / inside;
        }
        case 'diamond': {
            const edge = (right, down) => ((dx * right) + (dy * down)) / (1 - ((x * right) + (y * down)));
            return Math.max(edge(1, 1), edge(1, -1), edge(-1, 1), edge(-1, -1));
        }
        case 'path': {
            const distance = reachOf(box, from, toward);
            return Math.max(reach, distance === null ? 0 : 1 / distance);
        }
        default:
            return cornerReach(box, from, toward, reach);
    }
}

function cornerReach(box, from, toward, reach) {
    const radius = limitRadius(box.radius, box.w, box.h);
    const center = centerOf(box);
    const dx = toward.x - from.x;
    const dy = toward.y - from.y;
    const x = from.x - center.x;
    const y = from.y - center.y;
    const exitX = dx + (x * reach);
    const exitY = dy + (y * reach);
    const insetX = (box.w / 2) - radius;
    const insetY = (box.h / 2) - radius;
    if ((radius <= 0) || (Math.abs(exitX) <= insetX * reach) || (Math.abs(exitY) <= insetY * reach)) {
        return reach;
    }
    const cornerX = (Math.sign(exitX) * insetX) - x;
    const cornerY = (Math.sign(exitY) * insetY) - y;
    const length = (dx * dx) + (dy * dy);
    const across = (dx * cornerY) - (dy * cornerX);
    return length / ((dx * cornerX) + (dy * cornerY) + Math.sqrt(Math.max((length * radius * radius) - (across * across), 0)));
}

function labelZone(box, label) {
    const center = centerOf(box);
    switch (label.side) {
        case 'top':
            return { left: center.x + label.from, top: box.y - label.far, right: center.x + label.to, bottom: box.y };
        case 'right':
            return { left: box.x + box.w, top: center.y + label.from, right: box.x + box.w + label.far, bottom: center.y + label.to };
        case 'bottom':
            return { left: center.x + label.from, top: box.y + box.h, right: center.x + label.to, bottom: box.y + box.h + label.far };
        default:
            return { left: box.x - label.far, top: center.y + label.from, right: box.x, bottom: center.y + label.to };
    }
}

function ahead(side, from, to) {
    switch (side) {
        case 'top':
            return from.y - to.y;
        case 'right':
            return to.x - from.x;
        case 'bottom':
            return to.y - from.y;
        default:
            return from.x - to.x;
    }
}

function roomBetween(start, end) {
    return OPPOSITE_SIDES[start.side] === end.side ? ahead(start.side, start, end) : null;
}

function pastLabel(box, port, anchor) {
    const label = (box.labels ?? []).find((x) => x.side === anchor.side);
    if (!label) {
        return anchor;
    }
    const zone = labelZone(box, label);
    const horizontal = isHorizontal(anchor.side);
    if (horizontal ? (anchor.y <= zone.top) || (anchor.y >= zone.bottom) : (anchor.x <= zone.left) || (anchor.x >= zone.right)) {
        return anchor;
    }
    const outer = { ...anchor, [horizontal ? 'x' : 'y']: zone[anchor.side], depth: 0 };
    const depth = port ? ahead(anchor.side, anchor, outer) : 0;
    return depth < 0 ? anchor : { ...outer, depth, zone };
}

function crossing(from, delta, low, high) {
    if (delta === 0) {
        return (from > low) && (from < high) ? [Number.NEGATIVE_INFINITY, Number.POSITIVE_INFINITY] : [Number.POSITIVE_INFINITY, Number.NEGATIVE_INFINITY];
    }
    const first = (low - from) / delta;
    const second = (high - from) / delta;
    return [Math.min(first, second), Math.max(first, second)];
}

function exitOf(box, port, from, dx, dy) {
    let exit = 0;
    for (const label of port ? [] : (box.labels ?? [])) {
        const zone = labelZone(box, label);
        const [enterX, leaveX] = crossing(from.x, dx, zone.left, zone.right);
        const [enterY, leaveY] = crossing(from.y, dy, zone.top, zone.bottom);
        const leave = Math.min(leaveX, leaveY);
        if (Math.max(enterX, enterY) < leave) {
            exit = Math.max(exit, leave);
        }
    }
    return exit;
}

function linkAnchors(source, sourcePort, target, targetPort, form, grid, flow) {
    const { start, end } = outlineAnchors(source, sourcePort, target, targetPort, form, grid, flow);
    if (!source.labels && !target.labels) {
        return { start, end };
    }
    return pastLabels(source, sourcePort, target, targetPort, form, start, end, passesLabels(source, sourcePort, target, targetPort, start, end));
}

function passesLabels(source, sourcePort, target, targetPort, start, end) {
    const room = roomBetween(start, end);
    return (room === null) || (room < 0) || (roomBetween(pastLabel(source, sourcePort, start), pastLabel(target, targetPort, end)) >= MARKER_LENGTH);
}

function pastLabels(source, sourcePort, target, targetPort, form, start, end, passes) {
    if (form === 'straight') {
        const from = positionOf(start);
        const to = positionOf(end);
        const dx = to.x - from.x;
        const dy = to.y - from.y;
        const head = exitOf(source, sourcePort, from, dx, dy);
        const tail = exitOf(target, targetPort, to, -dx, -dy);
        return (1 - head - tail) * Math.sqrt((dx * dx) + (dy * dy)) < MARKER_LENGTH
            ? { start, end }
            : { start: { ...start, x: from.x + (dx * head), y: from.y + (dy * head), depth: 0 }, end: { ...end, x: to.x - (dx * tail), y: to.y - (dy * tail), depth: 0 } };
    }
    return passes ? { start: pastLabel(source, sourcePort, start), end: pastLabel(target, targetPort, end) } : { start, end };
}

function outlineAnchors(source, sourcePort, target, targetPort, form, grid, flow, spread = 0) {
    const tree = treeSides(flow, source, target);
    if (tree) {
        return { start: anchorAtMiddle(source, sourcePort, tree[0]), end: anchorAtMiddle(target, targetPort, tree[1]) };
    }
    const sourceToward = referenceOf(target, targetPort);
    const targetToward = referenceOf(source, sourcePort);
    if ((form ?? 'orthogonal') !== 'orthogonal') {
        return { start: anchorToward(source, sourcePort, sourceToward), end: anchorToward(target, targetPort, targetToward) };
    }
    const facing = facingSides(frameOf(source, sourcePort), frameOf(target, targetPort), grid);
    if (facing && (!sourcePort || (sourcePort.side === facing.sides[0])) && (!targetPort || (targetPort.side === facing.sides[1]))) {
        const start = anchorAlong(source, sourcePort, facing.sides[0], facing.along);
        const end = anchorAlong(target, targetPort, facing.sides[1], facing.along);
        if ((spread <= 0) || (hasRoom(source, sourcePort, start, spread) && hasRoom(target, targetPort, end, spread))) {
            return { start, end };
        }
    }
    return { start: anchorAtMiddle(source, sourcePort, sideToward(source, sourceToward)), end: anchorAtMiddle(target, targetPort, sideToward(target, targetToward)) };
}

function areLevel(start, end) {
    return (OPPOSITE_SIDES[start.side] === end.side) && (ahead(start.side, start, end) >= 0) && (ahead(turn(start.side, 1), start, end) === 0);
}

function hasRoom(box, port, anchor, spread) {
    return Boolean(port) || (roomAlong(box, anchor) >= Math.min(spread, roomAlong(box, anchorAtMiddle(box, port, anchor.side))));
}

function sideSpan(box, side) {
    return isHorizontal(side) ? spanOf(box.y, box.h) : spanOf(box.x, box.w);
}

function roomAlong(box, anchor) {
    const along = isHorizontal(anchor.side) ? anchor.y : anchor.x;
    const { from, to } = sideSpan(box, anchor.side);
    return Math.min(along - from, to - along);
}

function rangeAlong(box, anchor, toward) {
    const along = isHorizontal(anchor.side) ? anchor.y : anchor.x;
    const { from, to } = sideSpan(box, anchor.side);
    const before = Math.min(from - along, 0);
    const after = Math.max(to - along, 0);
    return (toward === 'right') || (toward === 'bottom') ? { low: before, high: after } : { low: -after, high: -before };
}

function roomAcross(box, normal) {
    const center = centerOf(box);
    return Math.min(1 / exitReach(box, center, movedBy(center, normal, 1)), 1 / exitReach(box, center, movedBy(center, normal, -1))) - CORNER_INSET;
}

function slide(box, port, anchor, toward, distance) {
    const point = stepOut(anchor, toward, distance);
    return anchorAlong(box, port, anchor.side, isHorizontal(anchor.side) ? point.y : point.x);
}

function treeSides(flow, source, target) {
    switch (flow) {
        case 'right':
            return ['right', 'left'];
        case 'left':
            return ['left', 'right'];
        case 'up':
            return ['top', 'bottom'];
        case 'down':
            return ['bottom', 'top'];
        case 'mindmap':
            return centerOf(target).x < centerOf(source).x ? ['left', 'right'] : ['right', 'left'];
        default:
            return null;
    }
}

function isHorizontal(side) {
    return (side === 'left') || (side === 'right');
}

function turn(side, quarters) {
    return SIDES[(SIDES.indexOf(side) + quarters) & 3];
}

function clamp(value, low, high) {
    return Math.min(Math.max(value, low), high);
}

function movedBy(point, direction, distance) {
    return { x: point.x + (direction.x * distance), y: point.y + (direction.y * distance) };
}

function normalOf(from, to) {
    const dx = to.x - from.x;
    const dy = to.y - from.y;
    const length = Math.sqrt((dx * dx) + (dy * dy));
    return length > 0 ? { x: dy / length, y: -dx / length } : { x: 0, y: -1 };
}

function headingOf(from, to) {
    if (from.x === to.x) {
        return to.y >= from.y ? 'bottom' : 'top';
    }
    return to.x > from.x ? 'right' : 'left';
}

function stepOut(point, side, length) {
    switch (side) {
        case 'top':
            return { x: point.x, y: point.y - length };
        case 'right':
            return { x: point.x + length, y: point.y };
        case 'bottom':
            return { x: point.x, y: point.y + length };
        default:
            return { x: point.x - length, y: point.y };
    }
}

function simplify(points) {
    const result = [];
    for (const point of points) {
        const last = result[result.length - 1];
        if (last && (last.x === point.x) && (last.y === point.y)) {
            continue;
        }
        if (result.length >= 2) {
            const before = result[result.length - 2];
            if (((before.x === last.x) && (last.x === point.x)) || ((before.y === last.y) && (last.y === point.y))) {
                result[result.length - 1] = point;
                continue;
            }
        }
        result.push(point);
    }
    return result;
}

export function gridMiddle(a, b, grid) {
    const middle = (a + b) / 2;
    if (!(grid > 0)) {
        return middle;
    }
    const first = Math.ceil(Math.min(a, b) / grid) * grid;
    const last = Math.floor(Math.max(a, b) / grid) * grid;
    return first > last ? middle : Math.min(Math.max(Math.round(middle / grid) * grid, first), last);
}

function bendBetween(start, startOut, end, endOut, axis, grid) {
    if (start.side === end.side) {
        return (ahead(start.side, startOut, endOut) > 0 ? endOut : startOut)[axis];
    }
    const middle = gridMiddle(startOut[axis], endOut[axis], grid);
    return (middle - start[axis]) * (end[axis] - middle) > 0 ? middle : (start[axis] + end[axis]) / 2;
}

function gridUp(value, grid) {
    return grid > 0 ? Math.ceil(value / grid) * grid : value;
}

function gridDown(value, grid) {
    return grid > 0 ? Math.floor(value / grid) * grid : value;
}

function further(point, side, grid) {
    const axis = isHorizontal(side) ? 'x' : 'y';
    return { ...point, [axis]: ((side === 'right') || (side === 'bottom') ? gridUp : gridDown)(point[axis], grid) };
}

function turnsBack(start, end) {
    return (OPPOSITE_SIDES[start.side] === end.side) && (ahead(start.side, start, end) < 0);
}

function outsOf(start, end, stub, spread, grid) {
    const startOut = stepOut(start, start.side, stub + spread);
    const endOut = stepOut(end, end.side, stub + spread);
    if (!(grid > 0)) {
        return [startOut, endOut];
    }
    const [startFar, endFar] = [start, end].map((anchor) => stepOut(further(stepOut(anchor, anchor.side, stub), anchor.side, grid), anchor.side, spread));
    const isShort = OPPOSITE_SIDES[start.side] === end.side ? (ahead(start.side, start, end) > 0) && (ahead(start.side, startFar, endFar) < 0) : start.side !== end.side;
    return isShort ? [startOut, endOut] : [startFar, endFar];
}

function aroundLine(start, end, source, target, stub, spread, grid) {
    const [startOut, endOut] = outsOf(start, end, stub, spread, grid);
    const horizontal = isHorizontal(start.side);
    const [axis, across, size] = horizontal ? ['x', 'y', 'h'] : ['y', 'x', 'w'];
    const [from, to] = [start.zone ? withZone(source, start.zone) : source, end.zone ? withZone(target, end.zone) : target].map((box) => [box[across], box[across] + box[size]]);
    const [low, high] = from[1] <= to[0] ? [from[1], to[0]] : [to[1], from[0]];
    const at = high - low >= stub + (spread * 2) ? gridMiddle(low, high, grid) : gridUp(Math.max(from[1], to[1]) + stub, grid) + spread;
    return simplify([{ x: start.x, y: start.y }, startOut, { [axis]: startOut[axis], [across]: at }, { [axis]: endOut[axis], [across]: at }, endOut, { x: end.x, y: end.y }]);
}

function orthogonalLine(start, end, stub, spread, grid) {
    const [startOut, endOut] = outsOf(start, end, stub, spread, grid);
    const points = [{ x: start.x, y: start.y }, startOut];
    if (isHorizontal(start.side) && isHorizontal(end.side)) {
        const bend = bendBetween(start, startOut, end, endOut, 'x', grid);
        points.push({ x: bend, y: startOut.y }, { x: bend, y: endOut.y });
    } else if (!isHorizontal(start.side) && !isHorizontal(end.side)) {
        const bend = bendBetween(start, startOut, end, endOut, 'y', grid);
        points.push({ x: startOut.x, y: bend }, { x: endOut.x, y: bend });
    } else if (isHorizontal(start.side)) {
        points.push({ x: endOut.x, y: startOut.y });
    } else {
        points.push({ x: startOut.x, y: endOut.y });
    }
    points.push(endOut, { x: end.x, y: end.y });
    return simplify(points);
}

function orthogonalRoute(start, end, stub, grid = 0) {
    return extendRoute(orthogonalLine(start, end, stub, 0, grid), start, end);
}

function extendRoute(route, start, end) {
    return (start.depth > 0) || (end.depth > 0) ? simplify([positionOf(start), ...route, positionOf(end)]) : route;
}

function positionOf(anchor) {
    return anchor.depth > 0 ? stepOut(anchor, anchor.side, -anchor.depth) : { x: anchor.x, y: anchor.y };
}

function curveRoute(start, end, stub) {
    const from = positionOf(start);
    const to = positionOf(end);
    const dx = to.x - from.x;
    const dy = to.y - from.y;
    const reach = Math.min(Math.max(stub, Math.sqrt((dx * dx) + (dy * dy)) / 2), MAX_CURVE_REACH);
    return [from, curveReach(from, start.side, reach), curveReach(to, end.side, reach), to];
}

function curveReach(point, side, reach) {
    const along = isHorizontal(side) ? point.x : point.y;
    return stepOut(point, side, Math.min(Math.max(ROUTE_RANGE - Math.abs(along), 0), reach));
}

function routeBetween(start, end, form, stub, grid = 0) {
    if (form === 'straight') {
        return [positionOf(start), positionOf(end)];
    }
    return form === 'curved' ? curveRoute(start, end, stub) : orthogonalRoute(start, end, stub, grid);
}

function findPort(box, id) {
    return id ? (box?.ports ?? []).find((p) => p.id === id) : undefined;
}

function narrowSpacing(rail, spacing, steps) {
    let narrow = Math.min(spacing, (rail.high - rail.low) / steps);
    for (const { index, place } of rail.places) {
        if ((place > rail.low) && (place < rail.high)) {
            narrow = Math.min(narrow, index > 0 ? (rail.high - place) / index : narrow, index < steps ? (place - rail.low) / (steps - index) : narrow);
        }
    }
    return narrow;
}

function settle(rail, index, wanted, spacing) {
    if (rail.places.length === 0) {
        return wanted;
    }
    let least = Number.NEGATIVE_INFINITY;
    let most = Number.POSITIVE_INFINITY;
    for (const { index: other, place } of rail.places) {
        if (other > index) {
            least = Math.max(least, place + (spacing * (other - index)));
        } else if (other < index) {
            most = Math.min(most, place - (spacing * (index - other)));
        }
    }
    return clamp(least > most ? (least + most) / 2 : clamp(wanted, least, most), rail.low, rail.high);
}

function hasPort(ends) {
    return Boolean(ends.from || ends.to);
}

function isHalf(ends) {
    return Boolean(ends.from) !== Boolean(ends.to);
}

function sameEnds(a, b) {
    return (a.from === b.from) && (a.to === b.to);
}

function sharesPorts(ends, index) {
    return hasPort(ends[index]) && (ends.filter((x) => sameEnds(x, ends[index])).length > 1);
}

function placeOn(box, anchor, toward, port) {
    return port.side === anchor.side ? ahead(toward, anchor, pointOfPort(box, port)) : null;
}

function placeAcross(box, normal, port) {
    const center = centerOf(box);
    const position = pointOfPort(box, port);
    return ((position.x - center.x) * normal.x) + ((position.y - center.y) * normal.y);
}

function resolveLane(lane, source, target) {
    const [from, to] = lane.reversed ? [target, source] : [source, target];
    return { ...lane, ends: lane.ends.map(([start, end]) => ({ from: findPort(from, start), to: findPort(to, end) })) };
}

class LaneShift {
    constructor(lane, source, target, form, stub, grid, flow, returns = false) {
        const { ends, index, reversed } = lane;
        const joinOf = ({ port }) => (port ? (sharesPorts(ends, index) ? 'branch' : 'fixed') : 'slide');
        const [fromJoin, toJoin] = (reversed ? [target, source] : [source, target]).map(joinOf);
        const free = (fromJoin !== 'fixed') && (toJoin !== 'fixed');
        const spread = (LANE_SPACING * (ends.length - 1)) / 2;
        let { start, end } = outlineAnchors(source.box, source.port, target.box, target.port, form, grid, flow, free ? spread : 0);
        if (reversed) {
            [source, target, start, end] = [target, source, end, start];
        }
        Object.assign(this, { lane, source, target, form, stub, grid, returns, fromJoin, toJoin, spacing: 0, spread: 0, offset: 0, bend: null });
        const plain = ends.findIndex((x) => !hasPort(x));
        const whole = (form === 'orthogonal') && isHalf(ends[index]) && !areLevel(start, end) && (plain >= 0)
            ? new LaneShift({ ...lane, index: plain, reversed: false }, { box: source.box }, { box: target.box }, form, stub, grid, null)
            : null;
        this.start = (fromJoin === 'slide') && (whole?.start.side === start.side) ? whole.start : start;
        this.end = (toJoin === 'slide') && (whole?.end.side === end.side) ? whole.end : end;
        const passes = passesLabels(source.box, source.port, target.box, target.port, this.start, this.end);
        const past = (from, to) => pastLabels(source.box, source.port, target.box, target.port, form, from, to, passes);
        ({ start: this.from, end: this.to } = past(this.start, this.end));
        const shifted = (form === 'orthogonal') || flow ? this.slideAlong(free, spread, whole?.spacing ?? Number.POSITIVE_INFINITY) : this.slideAcross();
        ({ start: this.first, end: this.last } = past(shifted.start, shifted.end));
    }

    slideAlong(free, spread, most) {
        const { source, target, start, end } = this;
        const { ends, index } = this.lane;
        const horizontal = isHorizontal(start.side);
        const straight = (this.form !== 'orthogonal') || (this.line(0).length === 2);
        const turns = !straight && (start.side !== end.side);
        const startSide = turn(start.side, -1);
        const endSide = turn(end.side, 1);
        const room = this.roomOf(() => roomAlong(source.box, start), () => roomAlong(target.box, end));
        const places = this.placesOf((port) => placeOn(source.box, start, startSide, port), (port) => placeOn(target.box, end, endSide, port));
        if (!straight || !hasPort(ends[index])) {
            this.addLevels(places, spread);
        }
        const rail = { low: -room, high: room, places };
        this.spacing = Math.min(this.spacingOf(turns || (straight !== horizontal) ? 1 : 0, turns || (straight === horizontal) ? 1 : 0, rail), most);
        this.spread = this.spreadOf(rail);
        const nominal = this.nominal(index);
        const held = straight && !free && (settle(rail, index, 0, this.spacing) === 0);
        this.offset = held ? nominal : settle(rail, index, straight && !free ? 0 : nominal, this.spacing);
        if (held) {
            this.fromJoin = 'fixed';
            this.toJoin = 'fixed';
        }
        this.setBend(normalOf(positionOf(this.from), positionOf(this.to)));
        return {
            start: this.fromJoin === 'slide' ? slide(source.box, source.port, start, startSide, this.offset) : start,
            end: this.toJoin === 'slide' ? slide(target.box, target.port, end, endSide, this.offset) : end,
        };
    }

    slideAcross() {
        const { source, target, fromJoin, toJoin } = this;
        const { index } = this.lane;
        const head = referenceOf(source.box, source.port);
        const tail = referenceOf(target.box, target.port);
        const normal = normalOf(head, tail);
        const room = this.roomOf(() => roomAcross(source.box, normal), () => roomAcross(target.box, normal));
        if ((fromJoin !== 'fixed') || (toJoin !== 'fixed')) {
            const weight = fromJoin === toJoin ? 1 : 0.5;
            const rail = { low: -room, high: room, places: this.placesOf((port) => placeAcross(source.box, normal, port), (port) => placeAcross(target.box, normal, port)) };
            this.spacing = this.spacingOf(Math.abs(normal.x) * weight, Math.abs(normal.y) * weight, rail);
            this.spread = this.spreadOf(rail);
            this.offset = settle(rail, index, this.nominal(index), this.spacing);
        }
        this.setBend(normal);
        const from = fromJoin === 'slide' ? movedBy(head, normal, this.offset) : head;
        const to = toJoin === 'slide' ? movedBy(tail, normal, this.offset) : tail;
        let { start, end } = this;
        if (fromJoin === 'slide') {
            start = anchorFrom(source.box, source.port, from, to, start.side);
            start = this.form === 'curved' ? this.besidePorts(source, start, turn(start.side, -1), 'from') : start;
        }
        if (toJoin === 'slide') {
            end = anchorFrom(target.box, target.port, to, from, end.side);
            end = this.form === 'curved' ? this.besidePorts(target, end, turn(end.side, 1), 'to') : end;
        }
        return { start, end };
    }

    roomOf(fromRoom, toRoom) {
        return Math.max(0, Math.min(this.fromJoin === 'slide' ? fromRoom() : Number.POSITIVE_INFINITY, this.toJoin === 'slide' ? toRoom() : Number.POSITIVE_INFINITY));
    }

    placesOf(fromPlace, toPlace) {
        const places = [];
        for (const [index, { from, to }] of this.lane.ends.entries()) {
            places.push({ index, place: (this.fromJoin === 'slide') && from ? fromPlace(from) : null }, { index, place: (this.toJoin === 'slide') && to ? toPlace(to) : null });
        }
        return places.filter(({ place }) => place !== null);
    }

    addLevels(places, spread) {
        const { ends } = this.lane;
        for (const [index, { from, to }] of ends.entries()) {
            if ((index === this.lane.index) || !isHalf(ends[index])) {
                continue;
            }
            const level = outlineAnchors(this.source.box, from, this.target.box, to, 'orthogonal', this.grid, null, sharesPorts(ends, index) ? spread : 0);
            if (!areLevel(level.start, level.end)) {
                continue;
            }
            const other = new LaneShift({ ...this.lane, index, reversed: false }, { box: this.source.box, port: from }, { box: this.target.box, port: to }, 'orthogonal', DEFAULT_LINK_TYPE.stub, this.grid, null);
            if ((this.fromJoin === 'slide') && !from && (other.first.side === this.start.side)) {
                places.push({ index, place: ahead(turn(this.start.side, -1), this.start, other.first) });
            }
            if ((this.toJoin === 'slide') && !to && (other.last.side === this.end.side)) {
                places.push({ index, place: ahead(turn(this.end.side, 1), this.end, other.last) });
            }
        }
    }

    besidePorts({ box, port }, anchor, toward, name) {
        const { ends, index } = this.lane;
        const places = ends.map((x, i) => ({ index: i, place: x[name] ? placeOn(box, anchor, toward, x[name]) : null })).filter(({ place }) => place !== null);
        const rail = { ...rangeAlong(box, anchor, toward), places };
        return slide(box, port, anchor, toward, settle(rail, index, 0, narrowSpacing(rail, LANE_SPACING, ends.length - 1)));
    }

    spacingOf(x, y, rail) {
        const { ends, width, height } = this.lane;
        const wide = Math.min(x > 0 ? width / x : Number.POSITIVE_INFINITY, y > 0 ? height / y : Number.POSITIVE_INFINITY);
        return narrowSpacing(rail, Math.max(LANE_SPACING, wide), ends.length - 1);
    }

    spreadOf(rail) {
        const { ends, index } = this.lane;
        const settled = rail.places.length > 0 ? ends.map((x, i) => (sameEnds(x, ends[index]) ? Math.abs(settle(rail, i, this.nominal(i), this.spacing)) : 0)) : [];
        return Math.max(this.nominal(0), ...settled);
    }

    nominal(index) {
        return (this.spacing * (this.lane.ends.length - 1 - (2 * index))) / 2;
    }

    setBend(normal) {
        const bends = (this.fromJoin === 'branch') && (this.toJoin === 'branch') && (this.offset !== 0);
        this.bend = bends ? { x: normal.x * this.offset, y: normal.y * this.offset } : null;
    }

    line(spread) {
        const { from, to, source, target, stub, grid } = this;
        return this.returns ? aroundLine(from, to, source.box, target.box, stub, spread, grid) : orthogonalLine(from, to, stub, spread, grid);
    }

    route() {
        const points = this.points();
        return this.lane.reversed ? points.reverse() : points;
    }

    points() {
        const { first, last, stub, bend } = this;
        if (this.form === 'orthogonal') {
            return extendRoute(this.displace(this.line(this.spread)), first, last);
        }
        const start = positionOf(first);
        const end = positionOf(last);
        if (this.form === 'straight') {
            return bend ? [start, { x: ((start.x + end.x) / 2) + bend.x, y: ((start.y + end.y) / 2) + bend.y }, end] : [start, end];
        }
        return this.bulge(curveRoute(first, last, stub));
    }

    displace(route) {
        const { from, to, fromJoin, toJoin, stub, spread, offset } = this;
        const start = { x: this.first.x, y: this.first.y };
        const end = { x: this.last.x, y: this.last.y };
        const count = route.length - 1;
        if (count === 0) {
            return simplify([start, end]);
        }
        const head = ahead(from.side, route[0], route[1]);
        const tail = ahead(to.side, route[count], route[count - 1]);
        const aside = (point, heading, distance) => stepOut(point, turn(heading, -1), distance);
        const step = ahead(turn(from.side, -1), start, end);
        if ((count === 1) && (step !== 0) && (fromJoin !== 'branch') && (toJoin !== 'branch')) {
            const across = turn(from.side, step > 0 ? -1 : 1);
            const middle = aside(stepOut(start, from.side, head / 2), across, offset);
            return simplify([start, middle, stepOut(middle, across, Math.abs(step)), end]);
        }
        if ((count === 1) && (from.side !== turn(to.side, 2)) && ((fromJoin === 'branch') || (toJoin === 'branch'))) {
            const along = headingOf(route[0], route[1]);
            const side = fromJoin === 'slide' ? from.side : turn(to.side, 2);
            const reach = Math.min(stub, ahead(along, route[0], route[1]) / 3);
            const leaving = stepOut(start, along, reach);
            const arriving = stepOut(end, along, -reach);
            return simplify([
                start,
                ...(fromJoin === 'branch' ? [leaving, aside(leaving, side, offset)] : []),
                ...(toJoin === 'branch' ? [aside(arriving, side, offset), arriving] : []),
                end,
            ]);
        }
        const ratio = this.ratioOf(route, head, tail);
        const inner = offset * ratio;
        const shifts = { slide: offset, branch: inner, fixed: 0 };
        const branchAt = (length) => Math.max(Math.min(stub, count === 1 ? length / 3 : (length - (spread * ratio)) / 2), 0);
        const points = [start];
        if (fromJoin === 'branch') {
            const branch = stepOut(start, from.side, branchAt(head));
            points.push(branch, aside(branch, from.side, inner));
        }
        let heading = from.side;
        let shift = shifts[fromJoin];
        for (let i = 1; i < count; i++) {
            const ending = i === count - 1;
            const next = ending ? turn(to.side, 2) : headingOf(route[i], route[i + 1]);
            const nextShift = ending ? shifts[toJoin] : inner;
            points.push(aside(aside(route[i], heading, shift), next, nextShift));
            heading = next;
            shift = nextShift;
        }
        if (toJoin === 'branch') {
            const branch = stepOut(end, to.side, branchAt(tail));
            points.push(aside(branch, turn(to.side, 2), inner), branch);
        }
        points.push(end);
        return simplify(points);
    }

    ratioOf(route, head, tail) {
        if ((this.spread <= 0) || (route.length < 3)) {
            return 1;
        }
        const spare = (length) => length - Math.min(LANE_SPACING, length / 2);
        let room = Math.min(spare(head), spare(tail));
        for (let i = 2; i < route.length - 1; i++) {
            if (headingOf(route[i - 2], route[i - 1]) === turn(headingOf(route[i], route[i + 1]), 2)) {
                room = Math.min(room, (Math.abs(route[i].x - route[i - 1].x) + Math.abs(route[i].y - route[i - 1].y)) / 4);
            }
        }
        return clamp(room / this.spread, 0, 1);
    }

    bulge(curve) {
        const { first, last, offset, bend } = this;
        if (bend) {
            return [curve[0], movedBy(curve[1], bend, 4 / 3), movedBy(curve[2], bend, 4 / 3), curve[3]];
        }
        const normal = normalOf({ x: curve[0].x + curve[1].x, y: curve[0].y + curve[1].y }, { x: curve[2].x + curve[3].x, y: curve[2].y + curve[3].y });
        const head = stepOut({ x: 0, y: 0 }, first.side, 1);
        const tail = stepOut({ x: 0, y: 0 }, last.side, 1);
        const headAcross = (head.x * normal.x) + (head.y * normal.y);
        const tailAcross = (tail.x * normal.x) + (tail.y * normal.y);
        const onward = ((head.y - tail.y) * normal.x) - ((head.x - tail.x) * normal.y);
        const across = (headAcross * headAcross) + (tailAcross * tailAcross);
        const distance = across > 1e-9 ? offset * (2 - onward) * 4 / 3 / across : 0;
        const further = (anchor, point, length) => {
            const position = positionOf(anchor);
            const reach = ahead(anchor.side, position, point);
            return curveReach(position, anchor.side, reach + clamp(length, -reach / 2, Math.abs(offset) * 2));
        };
        return [curve[0], further(first, curve[1], distance * headAcross), further(last, curve[2], distance * tailAcross), curve[3]];
    }
}

function loopRoute(loop, box, sourcePort, targetPort, form, stub) {
    const next = turn(loop.side, 1);
    const reversed = sourcePort ? sourcePort.side !== loop.side : targetPort?.side === loop.side;
    const [firstPort, secondPort] = reversed ? [targetPort, sourcePort] : [sourcePort, targetPort];
    const quarter = Math.min(box.w, box.h) / 4;
    const shift = Math.max(quarter - (LANE_SPACING * loop.lap), quarter / (1 + loop.lap));
    const start = pastLabel(box, firstPort, slide(box, firstPort, anchorAtMiddle(box, firstPort, loop.side), next, shift));
    const end = pastLabel(box, secondPort, slide(box, secondPort, anchorAtMiddle(box, secondPort, next), loop.side, shift));
    const around = [start.zone, end.zone].filter(Boolean).reduce(withZone, box);
    const reach = stub + (loop.lap * loop.step);
    const reachOut = (anchor) => Math.max(ahead(anchor.side, anchor, portPosition(around, anchor.side, 0, 0)), 0) + reach;
    const points = form === 'curved' ? roundLoop(start, end, reachOut(start), reachOut(end)) : squareLoop(start, end, reachOut(start), reachOut(end));
    return reversed ? points.reverse() : points;
}

function withZone(box, zone) {
    const x = Math.min(box.x, zone.left);
    const y = Math.min(box.y, zone.top);
    return { x, y, w: Math.max(box.x + box.w, zone.right) - x, h: Math.max(box.y + box.h, zone.bottom) - y };
}

function squareLoop(start, end, startReach, endReach) {
    const startOut = stepOut(start, start.side, startReach);
    const endOut = stepOut(end, end.side, endReach);
    const corner = isHorizontal(start.side) ? { x: startOut.x, y: endOut.y } : { x: endOut.x, y: startOut.y };
    return simplify([positionOf(start), { x: start.x, y: start.y }, startOut, corner, endOut, { x: end.x, y: end.y }, positionOf(end)]);
}

function roundLoop(start, end, startReach, endReach) {
    const control = (anchor, other, reach) => {
        const across = Math.max(ahead(anchor.side, positionOf(other), positionOf(anchor)), 0);
        return curveReach(positionOf(anchor), anchor.side, ((reach + anchor.depth) * 9 / 4) + (across * 7 / 12));
    };
    return [positionOf(start), control(start, end, startReach), control(end, start, endReach), positionOf(end)];
}

function loopDistance(box, port, side) {
    const position = pointOfPort(box, port);
    return isHorizontal(port.side)
        ? Math.abs(position.y - ((side === 'top') || (side === 'left') ? box.y : box.y + box.h))
        : Math.abs(position.x - ((side === 'top') || (side === 'right') ? box.x + box.w : box.x));
}

export function nextLoop(links, box, port) {
    const loops = [...links].filter((link) => link.loop && (shownSource(link) === box.id)).map((link) => link.loop);
    const step = Math.max(LANE_SPACING, ...loops.map((loop) => loop.step));
    const { side, lap } = SIDES
        .filter((corner) => !port || (port.side === corner) || (port.side === turn(corner, 1)))
        .map((corner) => ({ side: corner, lap: loops.filter((loop) => loop.side === corner).length, distance: port ? loopDistance(box, port, corner) : 0 }))
        .sort((a, b) => (a.lap - b.lap) || (a.distance - b.distance))[0];
    return { side, lap, step };
}

function shownPorts(link, source, target) {
    return [link.sourceBand || link.sourceGroup ? undefined : findPort(source, link.sourcePort), link.targetBand || link.targetGroup ? undefined : findPort(target, link.targetPort)];
}

export function routeLink(link, source, target, grid = 0, flow = null) {
    const [sourcePort, targetPort] = shownPorts(link, source, target);
    const form = link.form ?? 'orthogonal';
    const stub = link.stub ?? DEFAULT_LINK_TYPE.stub;
    if (link.loop) {
        return loopRoute(link.loop, source, sourcePort, targetPort, form, stub);
    }
    const plain = form === 'curved' ? outlineAnchors(source, sourcePort, target, targetPort, form, grid, flow) : null;
    const returns = (plain !== null) && turnsBack(plain.start, plain.end);
    const drawn = returns ? 'orthogonal' : form;
    if (link.lane) {
        return new LaneShift(resolveLane(link.lane, source, target), { box: source, port: sourcePort }, { box: target, port: targetPort }, drawn, stub, grid, flow, returns).route();
    }
    const { start, end } = linkAnchors(source, sourcePort, target, targetPort, drawn, grid, flow);
    return returns ? extendRoute(aroundLine(start, end, source, target, stub, 0, grid), start, end) : routeBetween(start, end, drawn, stub, grid);
}

export function fitRoute(points, source, target, form) {
    const from = movedOf(source);
    const to = movedOf(target);
    const shift = from && to && (distanceBetween(from, to) <= ROUTE_SLACK) ? from : { x: 0, y: 0 };
    switch (form) {
        case 'orthogonal':
            return fitLines(points, source, target, shift);
        case 'straight':
            return fitBends(points, source, target, shift);
        default:
            return null;
    }
}

function movedOf({ box, former }) {
    return former && (former.w === box.w) && (former.h === box.h) ? { x: box.x - former.x, y: box.y - former.y } : null;
}

function pointsFrom(route) {
    const points = [];
    for (let i = 1; i < (route?.length ?? 0); i += 2) {
        points.push({ x: route[i - 1], y: route[i] });
    }
    return points;
}

function flatten(points) {
    return points.flatMap(({ x, y }) => [x, y]);
}

function checkedRoute(points) {
    return points.every(({ x, y }) => (Math.abs(x) <= ROUTE_RANGE) && (Math.abs(y) <= ROUTE_RANGE)) ? points : null;
}

function fitLines(points, source, target, shift) {
    const lines = linesOf(points);
    if (lines.length === 0) {
        return null;
    }
    const last = lines.length - 1;
    const moved = lines.map((line) => ({ ...line, at: line.at + (line.horizontal ? shift.y : shift.x) }));
    if (last > 0) {
        moved[0] = followSide(lines[0], source);
        moved[last] = followSide(lines[last], target);
    }
    return settleLines(moved, source, target);
}

function linesOf(points) {
    const lines = [];
    const add = (horizontal, at) => {
        if (lines[lines.length - 1]?.horizontal !== horizontal) {
            lines.push({ horizontal, at: horizontal ? at.y : at.x });
        }
    };
    for (let i = 1; i < points.length; i++) {
        const from = points[i - 1];
        const to = points[i];
        const level = Math.abs(to.y - from.y) <= ROUTE_SLACK;
        const upright = Math.abs(to.x - from.x) <= ROUTE_SLACK;
        if (level !== upright) {
            add(level, from);
        } else if (lines.length > 0) {
            add(!lines[lines.length - 1].horizontal, level ? from : to);
        } else if (!level) {
            const wide = Math.abs(to.x - from.x) >= Math.abs(to.y - from.y);
            add(wide, from);
            add(!wide, to);
        }
    }
    return lines;
}

function mergeLines(lines) {
    const merged = [];
    for (const line of lines) {
        const before = merged[merged.length - 2];
        if (before && (Math.abs(before.at - line.at) <= ROUTE_SLACK)) {
            merged.pop();
        } else {
            merged.push(line);
        }
    }
    return merged;
}

function followSide(line, { box, former }) {
    const [start, size] = acrossOf(line, box);
    if (!former) {
        return { ...line, at: start + (size / 2) };
    }
    const [formerStart, formerSize] = acrossOf(line, former);
    return { ...line, at: formerSize === size ? line.at + (start - formerStart) : start + ((line.at - formerStart) * size / formerSize) };
}

function acrossOf(line, box) {
    return line.horizontal ? [box.y, box.h] : [box.x, box.w];
}

function settleLines(lines, source, target) {
    for (let rounds = lines.length + 3; rounds > 0; rounds--) {
        const before = [...lines];
        if (!attachLines(lines, source, target)) {
            return null;
        }
        const kept = sameLines(lines, before);
        lines.reverse();
        const attached = attachLines(lines, target, source);
        lines.reverse();
        if (!attached) {
            return null;
        }
        if (kept && sameLines(lines, before)) {
            return pointsOfLines(lines, source, target);
        }
    }
    return null;
}

function sameLines(a, b) {
    return (a.length === b.length) && a.every((line, i) => (line.horizontal === b[i].horizontal) && (line.at === b[i].at));
}

function attachLines(lines, end, other) {
    lines.splice(0, lastLineThrough(lines, end, other));
    if (end.port) {
        return attachToPort(lines, end, other);
    }
    lines[0] = withinSide(lines[0], end.box);
    while ((lines.length > 1) && !sideBefore(end.box, lines[0].horizontal, lines[1].at)) {
        lines.shift();
        lines[0] = withinSide(lines[0], end.box);
    }
    return true;
}

function lastLineThrough(lines, { box }, other) {
    if ((lines.length === 1) || covers(box, other.box)) {
        return 0;
    }
    const last = lines.length - 1;
    let end = endOfLine(lines[last], other, lines[last - 1].at) ?? cornerOf(lines[last - 1], lines[last]);
    for (let i = last; i > 0; i--) {
        const start = cornerOf(lines[i - 1], lines[i]);
        if (runsThrough(box, start, end)) {
            return i;
        }
        end = start;
    }
    return 0;
}

function endOfLine(line, { box, port }, next) {
    const side = port ? null : sideBefore(box, line.horizontal, next);
    if (!port && !side) {
        return null;
    }
    const at = port ? pointOfPort(box, port) : anchorAtMiddle(box, port, side);
    return line.horizontal ? { x: at.x, y: line.at } : { x: line.at, y: at.y };
}

function cornerOf(line, next) {
    return next.horizontal ? { x: line.at, y: next.at } : { x: next.at, y: line.at };
}

function runsThrough(box, from, to) {
    const [enterX, leaveX] = crossing(from.x, to.x - from.x, box.x, box.x + box.w);
    const [enterY, leaveY] = crossing(from.y, to.y - from.y, box.y, box.y + box.h);
    return Math.max(enterX, enterY, 0) < Math.min(leaveX, leaveY, 1);
}

function attachToPort(lines, { box, port }, other) {
    const anchor = anchorAtMiddle(box, port, port.side);
    const horizontal = isHorizontal(port.side);
    const line = { horizontal, at: horizontal ? anchor.y : anchor.x };
    if (lines[0].horizontal === horizontal) {
        lines[0] = line;
    } else {
        lines.unshift(line);
    }
    if ((lines.length === 1) || (roomTo(anchor, lines[1].at) >= ROUTE_LEAST)) {
        return true;
    }
    const outer = stepOut(pastLabel(box, port, anchor), port.side, MARKER_LENGTH);
    lines[1] = { ...lines[1], at: horizontal ? outer.x : outer.y };
    return (lines.length > 2) || (!other.port && (withinSide(lines[1], other.box).at === lines[1].at));
}

function withinSide(line, box) {
    const { from, to } = spanOf(...acrossOf(line, box));
    return { ...line, at: clamp(line.at, from, to) };
}

function sideBefore(box, horizontal, next) {
    const [low, high] = horizontal ? [box.x, box.x + box.w] : [box.y, box.y + box.h];
    if (next >= high + ROUTE_LEAST) {
        return horizontal ? 'right' : 'bottom';
    }
    if (next <= low - ROUTE_LEAST) {
        return horizontal ? 'left' : 'top';
    }
    return null;
}

function roomTo(anchor, next) {
    return ahead(anchor.side, anchor, isHorizontal(anchor.side) ? { x: next, y: anchor.y } : { x: anchor.x, y: next });
}

function pointsOfLines(lines, source, target) {
    const last = lines.length - 1;
    const ends = last === 0
        ? facingEnds(lines[0], source, target)
        : { start: endOnLine(source, lines[0], lines[1].at), end: endOnLine(target, lines[last], lines[last - 1].at) };
    return ends ? checkedRoute([positionOf(ends.start), ...lines.slice(1).map((line, i) => cornerOf(lines[i], line)), positionOf(ends.end)]) : null;
}

function facingEnds(line, source, target) {
    const from = frameOf(source.box, source.port);
    const to = frameOf(target.box, target.port);
    const [after, before] = line.horizontal
        ? [to.x - (from.x + from.w) > ROUTE_SLACK, from.x - (to.x + to.w) > ROUTE_SLACK]
        : [to.y - (from.y + from.h) > ROUTE_SLACK, from.y - (to.y + to.h) > ROUTE_SLACK];
    const side = line.horizontal ? (after ? 'right' : 'left') : (after ? 'bottom' : 'top');
    const opposite = OPPOSITE_SIDES[side];
    if ((after === before) || (source.port && (source.port.side !== side)) || (target.port && (target.port.side !== opposite))) {
        return null;
    }
    const start = anchorAlong(source.box, source.port, side, line.at);
    const end = anchorAlong(target.box, target.port, opposite, line.at);
    return pastLabels(source.box, source.port, target.box, target.port, 'orthogonal', start, end, passesLabels(source.box, source.port, target.box, target.port, start, end));
}

function endOnLine({ box, port }, line, next) {
    const anchor = anchorAlong(box, port, port?.side ?? sideBefore(box, line.horizontal, next), line.at);
    const past = pastLabel(box, port, anchor);
    return roomTo(past, next) >= ROUTE_LEAST ? past : anchor;
}

function fitBends(points, source, target, shift) {
    const bends = points.slice(1, -1).map(({ x, y }) => ({ x: x + shift.x, y: y + shift.y }));
    let count;
    do {
        count = bends.length;
        uncoverBends(bends, source, target);
        bends.reverse();
        uncoverBends(bends, target, source);
        bends.reverse();
    } while (count !== bends.length);
    return count === 0 ? null : checkedRoute([aimAt(source, bends[0]), ...bends, aimAt(target, bends[count - 1])]);
}

function uncoverBends(bends, end, other) {
    if ((bends.length > 0) && !covers(end.box, other.box)) {
        bends.splice(0, lastBendThrough(bends, end.box, aimAt(other, bends[bends.length - 1])));
    }
    while ((bends.length > 0) && (distanceBetween(aimAt(end, bends[0]), bends[0]) < ROUTE_LEAST)) {
        bends.shift();
    }
}

function lastBendThrough(bends, box, last) {
    let end = last;
    for (let i = bends.length; i > 0; i--) {
        const start = bends[i - 1];
        if (runsThrough(box, start, end)) {
            return i;
        }
        end = start;
    }
    return 0;
}

function aimAt({ box, port }, toward) {
    const from = positionOf(anchorToward(box, port, toward));
    const dx = toward.x - from.x;
    const dy = toward.y - from.y;
    const exit = exitOf(box, port, from, dx, dy);
    return (1 - exit) * Math.sqrt((dx * dx) + (dy * dy)) < MARKER_LENGTH ? from : { x: from.x + (dx * exit), y: from.y + (dy * exit) };
}

export function segmentsOfRoute(points) {
    const lines = mergeLines(linesOf(points));
    const corners = [points[0], ...lines.slice(1).map((line, i) => cornerOf(lines[i], line)), points[points.length - 1]];
    return lines.map((line, i) => ({ ...line, from: corners[i], to: corners[i + 1] }));
}

export function moveSegment(points, index, at, source, target, stub) {
    const lines = mergeLines(linesOf(points));
    const last = lines.length - 1;
    const moved = { ...lines[index], at };
    const leavesSource = (index === 0) && !slidesTo(source, moved);
    const leavesTarget = (index === last) && !slidesTo(target, moved);
    if (!leavesSource && !leavesTarget) {
        return settleLines(mergeLines(lines.map((line, i) => (i === index ? moved : line))), source, target);
    }
    const facing = last === 0 ? facingEnds(lines[0], source, target) : null;
    if ((last === 0) && !facing) {
        return null;
    }
    const share = leavesSource && leavesTarget ? 3 : 2;
    const step = (anchor, room) => {
        const out = stepOut(anchor, anchor.side, Math.max(Math.min(stub, room / share), MARKER_LENGTH));
        return [lines[index], { horizontal: !moved.horizontal, at: moved.horizontal ? out.x : out.y }];
    };
    const reach = (end, side, next) => {
        const anchor = facing ? facing[side] : endOnLine(end, lines[index], lines[next].at);
        return step(anchor, facing ? ahead(facing.start.side, facing.start, facing.end) : roomTo(anchor, lines[next].at));
    };
    const head = leavesSource ? reach(source, 'start', 1) : lines.slice(0, index);
    const tail = leavesTarget ? reach(target, 'end', last - 1).reverse() : lines.slice(index + 1);
    return settleLines(mergeLines([...head, moved, ...tail]), source, target);
}

function slidesTo({ box, port }, line) {
    return port ? Math.abs(line.at - acrossOf(line, pointOfPort(box, port))[0]) <= ROUTE_SLACK : withinSide(line, box).at === line.at;
}

export function moveBend(points, index, added, at, source, target) {
    const next = [...points.slice(0, added ? index + 1 : index), ...(at ? [at] : []), ...points.slice(index + 1)];
    return fitRoute(next, source, target, 'straight');
}

export function besideBend(points, index, added, source, target) {
    const last = points.length - 1;
    const pointAt = (i) => (i === 0 ? referenceOf(source.box, source.port) : (i === last ? referenceOf(target.box, target.port) : points[i]));
    return [pointAt(added ? index : index - 1), pointAt(index + 1)];
}

export function angledBend(beside, at, tolerance, place) {
    const lines = beside.flatMap((from) => ANGLES.map(([dx, dy]) => ({ from, dx, dy })));
    const corners = lines.flatMap((line, i) => lines.slice(i + 1).map((other) => {
        const cross = (line.dx * other.dy) - (line.dy * other.dx);
        const t = (((other.from.x - line.from.x) * other.dy) - ((other.from.y - line.from.y) * other.dx)) / cross;
        return line.from === other.from ? null : { x: line.from.x + (line.dx * t), y: line.from.y + (line.dy * t) };
    })).filter((point) => point && (distanceBetween(point, at) <= tolerance));
    const nearest = (points) => points.reduce((best, point) => (distanceBetween(point, at) < distanceBetween(best, at) ? point : best));
    if (corners.length > 0) {
        return roundPoint(nearest(corners));
    }
    const near = nearest(lines.map(({ from, dx, dy }) => {
        const t = (((at.x - from.x) * dx) + ((at.y - from.y) * dy)) / ((dx * dx) + (dy * dy));
        return { x: from.x + (dx * t), y: from.y + (dy * t), from, dx, dy };
    }));
    const t = near.dx === 0 ? place(near.y) - near.from.y : (place(near.x) - near.from.x) / near.dx;
    return roundPoint({ x: near.from.x + (near.dx * t), y: near.from.y + (near.dy * t) });
}

function roundPoint(point) {
    return { x: roundPlace(point.x), y: roundPlace(point.y) };
}

function snapValue(values, value, tolerance) {
    const near = values.filter((x) => Math.abs((x ?? NaN) - value) <= tolerance).sort((a, b) => Math.abs(a - value) - Math.abs(b - value));
    return near.length > 0 ? near[0] : null;
}

function roundPlace(value) {
    return Math.round(value * 100) / 100;
}

function sameRoute(a, b) {
    return (a.length === b.length) && a.every((point, i) => distanceBetween(point, b[i]) <= ROUTE_SLACK);
}

export function cornersOf(path) {
    const points = [];
    for (const part of (path ?? '').match(/[MLQ][^MLQ]*/g) ?? []) {
        if (part.startsWith('Q')) {
            points.pop();
        }
        points.push(routePoints(part)[0]);
    }
    return points;
}

export function handlePlace(from, to, margin, zones) {
    const dx = to.x - from.x;
    const dy = to.y - from.y;
    const least = margin / Math.sqrt((dx * dx) + (dy * dy));
    const covered = zones.map((zone) => {
        const [enterX, leaveX] = crossing(from.x, dx, zone.left, zone.right);
        const [enterY, leaveY] = crossing(from.y, dy, zone.top, zone.bottom);
        return [Math.max(enterX, enterY), Math.min(leaveX, leaveY)];
    }).filter(([enter, leave]) => enter < leave);
    const place = [0.5, ...covered.flat()]
        .filter((t) => (t >= least) && (t <= 1 - least) && !covered.some(([enter, leave]) => (t > enter) && (t < leave)))
        .sort((a, b) => Math.round((Math.abs(a - 0.5) - Math.abs(b - 0.5)) * 1e9))[0];
    return place === undefined ? null : { x: from.x + (dx * place), y: from.y + (dy * place) };
}

export function resizePlaces(box, zoom, badges = []) {
    const size = HANDLE_SIZE / zoom;
    const pad = (HANDLE_SIZE / 2 / zoom) + (SEGMENT_GAP / zoom);
    const taken = (box.ports ?? []).map((port) => {
        const { x, y } = pointOfPort(box, port);
        return { left: x - PORT_RADIUS, top: y - PORT_RADIUS, right: x + PORT_RADIUS, bottom: y + PORT_RADIUS };
    }).concat(badges);
    const zones = taken.map((zone) => ({ left: zone.left - pad, top: zone.top - pad, right: zone.right + pad, bottom: zone.bottom + pad }));
    const corner = (handle) => ({ x: handle.includes('w') ? box.x : box.x + box.w, y: handle.includes('n') ? box.y : box.y + box.h });
    return HANDLES.flatMap((handle) => {
        if (handle.length === 2) {
            const at = corner(handle);
            const covered = badges.some((zone) => (at.x + (size / 2) > zone.left) && (at.x - (size / 2) < zone.right) && (at.y + (size / 2) > zone.top) && (at.y - (size / 2) < zone.bottom));
            return covered ? [] : [{ handle, ...at }];
        }
        const [from, to] = ((handle === 'n') || (handle === 's') ? [`${handle}w`, `${handle}e`] : [`n${handle}`, `s${handle}`]).map(corner);
        const middle = { x: (from.x + to.x) / 2, y: (from.y + to.y) / 2 };
        const free = !zones.some((zone) => (middle.x > zone.left) && (middle.x < zone.right) && (middle.y > zone.top) && (middle.y < zone.bottom));
        const at = free ? middle : handlePlace(from, to, size + (SEGMENT_GAP / zoom), zones);
        return at ? [{ handle, ...at }] : [];
    });
}

export function formatNumber(value) {
    return String(Math.round(value * 100) / 100);
}

function cutPoint(end, toward, length) {
    if (!(length > 0)) {
        return end;
    }
    const dx = toward.x - end.x;
    const dy = toward.y - end.y;
    const distance = Math.sqrt((dx * dx) + (dy * dy));
    if (distance <= 0) {
        return end;
    }
    const ratio = Math.min(length, distance) / distance;
    return { x: end.x + (dx * ratio), y: end.y + (dy * ratio) };
}

export function toPath(points, form = 'orthogonal', sourceCut = 0, targetCut = 0, radius = 0) {
    if (points.length < 2) {
        return '';
    }
    const text = (point) => `${formatNumber(point.x)},${formatNumber(point.y)}`;
    const first = cutPoint(points[0], points[1], sourceCut);
    const last = cutPoint(points[points.length - 1], points[points.length - 2], targetCut);
    if ((form === 'curved') && (points.length === 4)) {
        return `M${text(first)}C${text(points[1])} ${text(points[2])} ${text(last)}`;
    }
    let path = `M${text(first)}`;
    for (let i = 1; i < points.length - 1; i++) {
        const corner = points[i];
        const previous = i === 1 ? first : points[i - 1];
        const next = i === points.length - 2 ? last : points[i + 1];
        const bend = radius > 0 ? Math.min(radius, Math.min(distanceBetween(previous, corner), distanceBetween(corner, next)) / 2) : 0;
        path += bend > 0
            ? `L${text(cutPoint(corner, previous, bend))}Q${text(corner)} ${text(cutPoint(corner, next, bend))}`
            : `L${text(corner)}`;
    }
    return `${path}L${text(last)}`;
}

function distanceBetween(from, to) {
    const dx = to.x - from.x;
    const dy = to.y - from.y;
    return Math.sqrt((dx * dx) + (dy * dy));
}

export function collectLines(boxes) {
    const x = [];
    const y = [];
    for (const box of boxes) {
        x.push({ value: box.x, box }, { value: box.x + (box.w / 2), box }, { value: box.x + box.w, box });
        y.push({ value: box.y, box }, { value: box.y + (box.h / 2), box }, { value: box.y + box.h, box });
    }
    x.sort((a, b) => a.value - b.value);
    y.sort((a, b) => a.value - b.value);
    return { x, y };
}

function lowerBound(lines, value) {
    let low = 0;
    let high = lines.length;
    while (low < high) {
        const middle = (low + high) >> 1;
        if (lines[middle].value < value) {
            low = middle + 1;
        } else {
            high = middle;
        }
    }
    return low;
}

function nearestLine(lines, value, tolerance) {
    const index = lowerBound(lines, value);
    let best = null;
    for (const line of [lines[index - 1], lines[index]]) {
        if (line && (Math.abs(line.value - value) <= tolerance) && (!best || (Math.abs(line.value - value) < Math.abs(best.value - value)))) {
            best = line;
        }
    }
    return best;
}

export function snapAxis(lines, values, tolerance) {
    let best = null;
    for (const value of values) {
        const line = nearestLine(lines, value, tolerance);
        if (line && (!best || (Math.abs(line.value - value) < Math.abs(best.delta)))) {
            best = { delta: line.value - value, value: line.value };
        }
    }
    return best;
}

export function matchingLines(lines, values) {
    const result = [];
    for (const value of values) {
        for (let i = lowerBound(lines, value - GUIDE_EPSILON); (i < lines.length) && (lines[i].value <= value + GUIDE_EPSILON); i++) {
            result.push(lines[i]);
        }
    }
    return result;
}

export function gridSnap(value, size) {
    return size > 0 ? Math.round(value / size) * size : value;
}

export function gridAnchor(bounds, centered) {
    return centered ? { x: bounds.x + (bounds.w / 2), y: bounds.y + (bounds.h / 2) } : { x: bounds.x, y: bounds.y };
}

export function keyStep(value, sign, size, grid) {
    if (size === 'pixel') {
        return sign;
    }
    if (!(grid > 0)) {
        return sign * (size === 'large' ? KEY_MOVE_PIXELS : 1);
    }
    const cells = value / grid;
    const near = Math.round(cells);
    const start = Math.abs(cells - near) < GRID_EPSILON ? near : (sign > 0 ? Math.floor(cells) : Math.ceil(cells));
    return ((start + (sign * (size === 'large' ? KEY_MOVE_LARGE : 1))) * grid) - value;
}

function compareIds(a, b) {
    return a < b ? -1 : (a > b ? 1 : 0);
}

function distanceSquared(from, to) {
    return ((to.x - from.x) * (to.x - from.x)) + ((to.y - from.y) * (to.y - from.y));
}

export function readingOrder(items) {
    const rows = [];
    for (const item of [...items].sort((a, b) => (a.y - b.y) || compareIds(a.id, b.id))) {
        const row = rows[rows.length - 1];
        if (row && ((item.y - row[row.length - 1].y) < READING_ROW)) {
            row.push(item);
        } else {
            rows.push([item]);
        }
    }
    const order = [];
    for (const row of rows) {
        row.sort((a, b) => (a.x - b.x) || compareIds(a.id, b.id));
        for (let i = 0; i < row.length - 2; i++) {
            const current = row[i];
            const next = row[i + 1];
            const after = row[i + 2];
            if ((distanceSquared(current, after) < (distanceSquared(current, next) * 0.9)) &&
                (Math.abs(Math.atan2(after.y - current.y, after.x - current.x) * 180 / Math.PI) <= READING_ANGLE)) {
                row[i + 1] = after;
                row[i + 2] = next;
            }
        }
        for (const item of row) {
            order.push(item.id);
        }
    }
    return order;
}

export function neighborInDirection(from, candidates, direction, cone = false) {
    const horizontal = (direction === 'left') || (direction === 'right');
    const sign = (direction === 'right') || (direction === 'down') ? 1 : -1;
    const axes = (box) => (horizontal ? { start: box.x, size: box.w, cross: box.y, crossSize: box.h } : { start: box.y, size: box.h, cross: box.x, crossSize: box.w });
    const own = axes(from);
    const ownCenter = own.start + (own.size / 2);
    const ownCross = own.cross + (own.crossSize / 2);
    const scored = [];
    let nearest = Infinity;
    for (const candidate of candidates) {
        const other = axes(candidate);
        const cross = other.cross + (other.crossSize / 2);
        const forward = (((other.start + (other.size / 2)) - ownCenter) * sign) - (Math.abs(other.size - own.size) / 2);
        if (forward <= (Math.min(other.size, own.size) / 2)) {
            continue;
        }
        const sideways = Math.max(Math.abs(cross - ownCross) - (Math.abs(other.crossSize - own.crossSize) / 2), 0);
        if (cone && (sideways > forward)) {
            continue;
        }
        const distance = forward + (((NEIGHBOR_SIDEWAYS * sideways) ** 2) / forward);
        nearest = Math.min(nearest, distance);
        scored.push({ candidate, cross, offset: Math.abs(cross - ownCross), distance });
    }
    if (scored.length === 0) {
        return null;
    }
    const limit = nearest + Math.max(nearest * NEIGHBOR_TIE, 1);
    const offsets = (a, b) => (Math.abs(a.offset - b.offset) > 1 ? a.offset - b.offset : 0);
    return scored
        .filter((item) => item.distance <= limit)
        .sort((a, b) => ((a.candidate.rank ?? 2) - (b.candidate.rank ?? 2)) || offsets(a, b) || (a.cross - b.cross) || (a.distance - b.distance) || compareIds(a.candidate.id, b.candidate.id))[0].candidate.id;
}

export function typedCharacter(event, mac) {
    const typing = event.getModifierState?.('AltGraph') || (!event.ctrlKey && !event.metaKey && (!event.altKey || mac));
    return typing && ([...(event.key ?? '')].length === 1) ? event.key : null;
}

export function typingState(command, asking, waiting) {
    if (!command || (command.appCanExecute && !asking && !command.enabled)) {
        return null;
    }
    return waiting || (command.appCanExecute && asking) ? 'wait' : 'start';
}

export function keepsTool(locked, keys, mac) {
    return locked || (mac ? keys.meta : keys.ctrl);
}

export function currentTool(options, current, number) {
    return options.toolNumber < number ? { ...options, tool: current.tool, placingType: current.placingType, placingItem: current.placingItem } : options;
}

export function itemType(item) {
    return { name: null, item, w: item.w, h: item.h, group: true };
}

export function samePlacement(a, b) {
    return (a === b) || (!!a?.item && !!b?.item && (JSON.stringify(a.item) === JSON.stringify(b.item)));
}

export function placementAnchor(type, bounds) {
    return type.item ? { x: bounds.x - type.item.x, y: bounds.y - type.item.y } : gridAnchor(bounds, !type.group);
}

export function canNestAll(schema, type, parent) {
    return (type.item?.types ?? [type.name]).every((name) => canNest(schema, name, parent));
}

export function canHold(schema, table, parent, count) {
    const max = schema.types.get(parent.type)?.maxChildren ?? null;
    return (max === null) || ((table.children.get(parent.id)?.length ?? 0) + (parent.hiddenChildren ?? 0) + count <= max);
}

export function isFull(schema, type, countOf) {
    return Object.entries(type.item?.counts ?? { [type.name]: 1 }).some(([name, count]) => {
        const max = schema.types.get(name)?.max ?? null;
        return (max !== null) && (countOf(name) + count > max);
    });
}

const EXTERNAL_URL_LENGTH = 8192;

export function externalKinds(types) {
    const list = Array.from(types ?? []);
    return { files: list.includes('Files'), url: list.includes('text/uri-list'), text: list.includes('text/plain') };
}

export function externalUrl(list) {
    const url = (list ?? '').split(/\r?\n/).map((line) => line.trim()).find((line) => (line !== '') && !line.startsWith('#')) ?? null;
    return url && (url.length <= EXTERNAL_URL_LENGTH) ? url : null;
}

export function addressOf(text) {
    const address = (text ?? '').trim();
    return /^https?:\/\/\S+$/i.test(address) && (address.length <= EXTERNAL_URL_LENGTH) ? address : null;
}

export function externalContent(data) {
    const items = Array.from(data.items ?? []);
    const files = items.length > 0
        ? items.filter((item) => !item.webkitGetAsEntry?.()?.isDirectory).map((item) => item.getAsFile()).filter(Boolean)
        : Array.from(data.files ?? []);
    const text = data.getData('text/plain') || null;
    return { files, text, url: externalUrl(data.getData('text/uri-list')) ?? addressOf(text) };
}

export async function clipboardContent(items) {
    const files = [];
    const texts = new Map();
    for (const item of items) {
        for (const type of item.types) {
            if (type.startsWith('image/')) {
                files.push(new File([await item.getType(type)], `image.${type.slice(6).split('+')[0]}`, { type }));
            } else if (((type === 'text/plain') || (type === 'text/html')) && !texts.has(type)) {
                texts.set(type, await (await item.getType(type)).text());
            }
        }
    }
    const text = texts.get('text/plain') || null;
    return { files, text, url: addressOf(text), html: texts.get('text/html') ?? '' };
}

export function copiedElements(html) {
    if (!html?.includes('data-mussel-diagram')) {
        return null;
    }
    const copied = new DOMParser().parseFromString(html, 'text/html').querySelector('[data-mussel-diagram]');
    const json = copied?.getAttribute('data-mussel-diagram');
    return json ? { json, id: copied.getAttribute('data-mussel-copy') ?? '' } : null;
}

export function openClipboardWrite(types) {
    if (!navigator.clipboard?.write || (typeof ClipboardItem === 'undefined')) {
        return null;
    }
    const write = {};
    const ready = new Promise((resolve, reject) => {
        write.resolve = resolve;
        write.reject = () => reject(new Error('Nothing to copy'));
    });
    ready.catch(() => { });
    try {
        const parts = types.map((type) => [type, ready.then((content) => new Blob([content[type]], { type }))]);
        write.done = navigator.clipboard.write([new ClipboardItem(Object.fromEntries(parts))]).then(() => true, () => false);
    } catch {
        write.done = Promise.resolve(false);
    }
    return write;
}

export function dropEffectOf(allowed) {
    if (/^(copy|all|uninitialized)/.test(allowed)) {
        return 'copy';
    }
    return /^link/.test(allowed) ? 'link' : 'move';
}

const PREVIEW_DELAY = 400;
const PREVIEW_NEXT_DELAY = 100;
const PREVIEW_MAX_WIDTH = 280;
const PREVIEW_MAX_HEIGHT = 200;
const PREVIEW_MARGIN = 8;
const PREVIEW_GAP = 8;

export function previewSize(content) {
    const width = content.width + (2 * PREVIEW_MARGIN);
    const height = content.height + (2 * PREVIEW_MARGIN);
    const scale = Math.min(1, PREVIEW_MAX_WIDTH / width, PREVIEW_MAX_HEIGHT / height);
    return { viewBox: [content.x - PREVIEW_MARGIN, content.y - PREVIEW_MARGIN, width, height], width: width * scale, height: height * scale };
}

export function previewPosition(palette, row, size, width, height) {
    const place = (left, top) => ({ left: Math.max(0, Math.min(left, width - size.width)), top: Math.max(0, Math.min(top, height - size.height)) });
    const middle = row.top + ((row.height - size.height) / 2);
    const right = palette.right + PREVIEW_GAP;
    if (right + size.width <= width) {
        return place(right, middle);
    }
    const left = palette.left - PREVIEW_GAP - size.width;
    if (left >= 0) {
        return place(left, middle);
    }
    const below = row.top + row.height + PREVIEW_GAP;
    return place(row.left, below + size.height <= height ? below : row.top - PREVIEW_GAP - size.height);
}

export function revealShift(view, width, height, rect, margin, center) {
    const axis = (offset, size, start, length) => {
        const low = (start * view.zoom) + offset;
        const high = low + (length * view.zoom);
        let shift;
        if ((high - low) > (size - (margin * 2))) {
            if (center) {
                shift = ((size - (high - low)) / 2) - low;
            } else {
                shift = low > margin ? margin - low : (high < size - margin ? size - margin - high : 0);
            }
        } else {
            shift = low < margin ? margin - low : (high > size - margin ? size - margin - high : 0);
        }
        return Math.abs(shift) < REVEAL_EPSILON ? 0 : shift;
    };
    return { x: axis(view.x, width, rect.x, rect.width), y: axis(view.y, height, rect.y, rect.height) };
}

export function followShift(view, width, height, before, after, margin) {
    const was = revealShift(view, width, height, before, margin, false);
    const now = revealShift(view, width, height, after, margin, false);
    const axis = (a, b) => ((Math.abs(b) > Math.abs(a)) && ((a === 0) || (Math.sign(a) === Math.sign(b))) ? b - a : 0);
    return { x: axis(was.x, now.x), y: axis(was.y, now.y) };
}

export function aimAxis(aim, speed, position, threshold) {
    if (speed === 0) {
        aim.ready = true;
        return 0;
    }
    if (!aim.ready) {
        aim.from ??= position;
        aim.ready = (speed < 0 ? aim.from - position : position - aim.from) >= threshold;
    }
    return aim.ready ? speed : 0;
}

function panAims() {
    return { x: { ready: false, from: null }, y: { ready: false, from: null } };
}

export function startLongPress(press, run) {
    press.timer = setTimeout(() => {
        press.timer = setTimeout(run, LATE_MOVE_WAIT);
    }, LONG_PRESS_DELAY - LATE_MOVE_WAIT);
}

export function gridTile(style, spacing, zoom, interval, majorWidth) {
    const count = interval > 0 ? interval : 1;
    const size = spacing * count;
    const half = spacing / 2;
    const shapes = [];
    if (style === 'lines') {
        const line = (i) => `M${half + (i * spacing)},0V${size}M0,${half + (i * spacing)}H${size}`;
        if (interval > 0) {
            shapes.push({ tag: 'path', class: 'mussel-diagram-grid-major', d: line(0), 'stroke-width': majorWidth / zoom });
        }
        const minor = [];
        for (let i = interval > 0 ? 1 : 0; i < count; i++) {
            minor.push(line(i));
        }
        if (minor.length > 0) {
            shapes.push({ tag: 'path', class: 'mussel-diagram-grid-minor', d: minor.join(''), 'stroke-width': 1 / zoom });
        }
    } else {
        for (let i = 0; i < count; i++) {
            for (let j = 0; j < count; j++) {
                const major = (interval > 0) && (i === 0) && (j === 0);
                shapes.push({ tag: 'circle', class: major ? 'mussel-diagram-grid-major' : 'mussel-diagram-grid-minor', cx: half + (i * spacing), cy: half + (j * spacing), r: 1 / zoom });
            }
        }
    }
    return { size, offset: -half, shapes };
}

export function dashPeriod(value) {
    const parts = String(value ?? '').split(/[\s,]+/).map(parseFloat).filter((x) => Number.isFinite(x) && (x >= 0));
    const sum = parts.reduce((total, x) => total + x, 0);
    return sum > 0 ? sum * ((parts.length % 2) + 1) : 0;
}

export function pagePath(extent, page, area, zoom, period) {
    const { width, height } = page;
    const left = Math.min(0, Math.floor(extent.left / width));
    const top = Math.min(0, Math.floor(extent.top / height));
    const right = Math.max(1, Math.ceil(extent.right / width));
    const bottom = Math.max(1, Math.ceil(extent.bottom / height));
    const outer = (width * zoom < PAGE_MINIMUM) || (height * zoom < PAGE_MINIMUM);
    const step = period / zoom;
    const span = (from, to, low, high) => {
        const start = (step > 0) && (low > from) ? from + (Math.floor((low - from) / step) * step) : Math.max(from, low);
        const end = Math.min(to, high);
        return start < end ? [start, end] : null;
    };
    const lines = (first, last, size, low, high) => {
        const from = Math.max(first, Math.ceil(low / size));
        const to = Math.min(last, Math.floor(high / size));
        if (outer) {
            return [first, last].filter((index) => (index >= from) && (index <= to));
        }
        const picked = [];
        for (let i = 0; i <= to - from; i++) {
            picked.push(from + i);
        }
        return picked;
    };
    let d = '';
    const vertical = span(top * height, bottom * height, area.y, area.y + area.h);
    if (vertical) {
        for (const column of lines(left, right, width, area.x, area.x + area.w)) {
            d += `M${formatNumber(column * width)},${formatNumber(vertical[0])}V${formatNumber(vertical[1])}`;
        }
    }
    const horizontal = span(left * width, right * width, area.x, area.x + area.w);
    if (horizontal) {
        for (const row of lines(top, bottom, height, area.y, area.y + area.h)) {
            d += `M${formatNumber(horizontal[0])},${formatNumber(row * height)}H${formatNumber(horizontal[1])}`;
        }
    }
    return d;
}

export function resizeEdges(box, handle, dx, dy) {
    return {
        left: box.x + (handle.includes('w') ? dx : 0),
        top: box.y + (handle.includes('n') ? dy : 0),
        right: box.x + box.w + (handle.includes('e') ? dx : 0),
        bottom: box.y + box.h + (handle.includes('s') ? dy : 0),
    };
}

function sizeLimits(type) {
    return { minW: type?.minW ?? MIN_SIZE, minH: type?.minH ?? MIN_SIZE, maxW: type?.maxW, maxH: type?.maxH };
}

export function limitResize(edges, handle, limits) {
    let { left, top, right, bottom } = edges;
    const inner = limits.inner;
    const maxW = limits.maxW ?? Number.POSITIVE_INFINITY;
    const maxH = limits.maxH ?? Number.POSITIVE_INFINITY;
    if (handle.includes('w')) {
        left = Math.min(Math.max(left, right - maxW), right - limits.minW, inner ? inner.left : Number.POSITIVE_INFINITY);
    }
    if (handle.includes('e')) {
        right = Math.max(Math.min(right, left + maxW), left + limits.minW, inner ? inner.right : Number.NEGATIVE_INFINITY);
    }
    if (handle.includes('n')) {
        top = Math.min(Math.max(top, bottom - maxH), bottom - limits.minH, inner ? inner.top : Number.POSITIVE_INFINITY);
    }
    if (handle.includes('s')) {
        bottom = Math.max(Math.min(bottom, top + maxH), top + limits.minH, inner ? inner.bottom : Number.NEGATIVE_INFINITY);
    }
    return { x: left, y: top, w: right - left, h: bottom - top };
}

export function moveLock(dx, dy, lock, shift) {
    const fixed = { x: !!lock?.x, y: !!lock?.y };
    if (shift && !fixed.x && !fixed.y) {
        if (Math.abs(dx) > Math.abs(dy)) {
            fixed.y = true;
        } else {
            fixed.x = true;
        }
    }
    return fixed;
}

export function axisLock(table, schema, roots) {
    const starts = new Set(roots.flatMap((id) => {
        const box = table.boxes.get(id);
        return box?.kind === 'overlay' ? (box.members ?? []) : [id];
    }));
    const axes = [...starts].map((id) => table.boxes.get(id)).filter((b) => b && !starts.has(b.parent)).map((b) => schema.types.get(b.type)?.axis);
    return { x: axes.includes('y'), y: axes.includes('x') };
}

export function aspectAxis(box, handle, edges) {
    if ((handle === 'n') || (handle === 's')) {
        return 'y';
    }
    if ((handle === 'e') || (handle === 'w')) {
        return 'x';
    }
    return ((edges.right - edges.left) / box.w) >= ((edges.bottom - edges.top) / box.h) ? 'x' : 'y';
}

export function aspectResize(box, handle, edges, limits, axis) {
    const fromRight = handle.includes('w');
    const fromBottom = handle.includes('n');
    const ax = fromRight ? box.x + box.w : box.x;
    const ay = fromBottom ? box.y + box.h : box.y;
    const inner = limits.inner;
    const needW = inner ? (fromRight ? ax - inner.left : inner.right - ax) : 0;
    const needH = inner ? (fromBottom ? ay - inner.top : inner.bottom - ay) : 0;
    const driven = axis === 'x' ? (edges.right - edges.left) / box.w : (edges.bottom - edges.top) / box.h;
    const most = Math.min((limits.maxW ?? Number.POSITIVE_INFINITY) / box.w, (limits.maxH ?? Number.POSITIVE_INFINITY) / box.h);
    const scale = Math.max(Math.min(driven, most), limits.minW / box.w, limits.minH / box.h, needW / box.w, needH / box.h);
    const w = box.w * scale;
    const h = box.h * scale;
    return { x: fromRight ? ax - w : ax, y: fromBottom ? ay - h : ay, w, h };
}

function resolvePoint(box, portId) {
    if (!box || !box.registered) {
        return null;
    }
    if (portId) {
        const port = findPort(box, portId);
        return port ? { box, port } : null;
    }
    return box.whole ? { box, port: null } : null;
}

function resolveEnd(table, end) {
    return end.band ? { box: null, port: null } : resolvePoint(table.boxes.get(end.element), end.port);
}

function linksAt(table, element, portId, exceptLinkId) {
    let count = table.boxes.get(element)?.hiddenLinks?.[portId] ?? 0;
    for (const link of table.linksByBox.get(element) ?? []) {
        if (link.id === exceptLinkId) {
            continue;
        }
        if (((link.source === element) && ((link.sourcePort ?? null) === portId)) || ((link.target === element) && ((link.targetPort ?? null) === portId))) {
            count++;
        }
    }
    return count;
}

function accepts(port, type) {
    return !port || ((!port.accepts || port.accepts.includes(type)) && (!port.rejects || !port.rejects.includes(type)));
}

function makesCycle(table, sourceId, targetId, linkType, exceptLinkId) {
    if (sourceId === targetId) {
        return true;
    }
    const seen = new Set([targetId]);
    const queue = [targetId];
    while (queue.length > 0) {
        const current = queue.shift();
        for (const link of table.linksByBox.get(current) ?? []) {
            if ((link.source !== current) || (link.type !== linkType) || (link.id === exceptLinkId)) {
                continue;
            }
            if (link.target === sourceId) {
                return true;
            }
            if (!seen.has(link.target)) {
                seen.add(link.target);
                queue.push(link.target);
            }
        }
    }
    return false;
}

export function checkConnection(table, schema, sourceEnd, targetEnd, linkTypeName, exceptLinkId) {
    const source = resolveEnd(table, sourceEnd);
    const target = resolveEnd(table, targetEnd);
    if (!source || !target) {
        return 'noConnectionPoint';
    }
    if ((source.port?.direction === 'in') || (target.port?.direction === 'out')) {
        return 'direction';
    }
    if (source.port?.kind && target.port?.kind && (source.port.kind !== target.port.kind)) {
        return 'portKind';
    }
    if ((source.box && !source.box.connectable) || (target.box && !target.box.connectable)) {
        return 'permission';
    }
    const sourcePort = sourceEnd.port ?? null;
    const targetPort = targetEnd.port ?? null;
    if (((source.port?.max ?? null) !== null) && (linksAt(table, sourceEnd.element, sourcePort, exceptLinkId) >= source.port.max)) {
        return 'limit';
    }
    if (((target.port?.max ?? null) !== null) && (linksAt(table, targetEnd.element, targetPort, exceptLinkId) >= target.port.max)) {
        return 'limit';
    }
    const type = schema.linkTypes.get(linkTypeName) ?? DEFAULT_LINK_TYPE;
    if (!type.allowSelf && (sourceEnd.element === targetEnd.element)) {
        return 'selfOrDuplicate';
    }
    if (!type.allowDuplicate) {
        for (const link of table.linksByBox.get(sourceEnd.element) ?? []) {
            if ((link.id !== exceptLinkId) && (link.source === sourceEnd.element) && ((link.sourcePort ?? null) === sourcePort) &&
                (link.target === targetEnd.element) && ((link.targetPort ?? null) === targetPort)) {
                return 'selfOrDuplicate';
            }
        }
    }
    if (source.box && target.box) {
        if (!accepts(source.port, target.box.type) || !accepts(target.port, source.box.type)) {
            return 'peerType';
        }
        if (!type.allowCrossParent && ((source.box.parent ?? null) !== (target.box.parent ?? null))) {
            return 'crossParent';
        }
    }
    if (!type.allowCycles && makesCycle(table, sourceEnd.element, targetEnd.element, linkTypeName, exceptLinkId)) {
        return 'cycle';
    }
    return null;
}

export function nearestPorts(table, schema, link, source, target) {
    const [formerSource, formerTarget] = [table.boxes.get(link.source), table.boxes.get(link.target)];
    const near = (x, y) => Math.abs(x - y) <= 1e-6;
    const sameSize = (before, after) => near(before.w, after.w) && near(before.h, after.h);
    if ((source.id !== link.source) || (target.id !== link.target) || (source.id === target.id) || (near(target.x - source.x, formerTarget.x - formerSource.x) &&
        near(target.y - source.y, formerTarget.y - formerSource.y) && sameSize(formerSource, source) && sameSize(formerTarget, target))) {
        return null;
    }
    const portsOf = (box, id) => {
        const port = findPort(box, id);
        return (port?.group ?? null) === null ? [port] : box.ports.filter((x) => x.group === port.group);
    };
    const distance = (start, end) => {
        const [from, to] = [referenceOf(source, start), referenceOf(target, end)];
        return Math.sqrt(((to.x - from.x) * (to.x - from.x)) + ((to.y - from.y) * (to.y - from.y)));
    };
    const pairs = portsOf(source, link.sourcePort).flatMap((start) => portsOf(target, link.targetPort).map((end) => ({ start, end, length: distance(start, end) })));
    const current = distance(findPort(source, link.sourcePort), findPort(target, link.targetPort));
    while (true) {
        let best = null;
        for (const pair of pairs) {
            if (!pair.refused && (pair.length < (best?.length ?? current) - 1e-6)) {
                best = pair;
            }
        }
        if (!best) {
            return null;
        }
        const [sourcePort, targetPort] = [best.start?.id ?? null, best.end?.id ?? null];
        if (!checkConnection(table, schema, { element: link.source, port: sourcePort }, { element: link.target, port: targetPort }, link.type, link.id)) {
            return { sourcePort, targetPort };
        }
        best.refused = true;
    }
}

export function linkBetween(table, from, end, linkType) {
    if (findPort(table.boxes.get(from.element), from.port)?.direction !== 'in') {
        return { source: from, target: end, linkType };
    }
    return { source: end, target: from, linkType: findPort(table.boxes.get(end.element), end.port)?.linkType ?? linkType };
}

export function canNest(schema, typeName, parent) {
    const type = schema.types.get(typeName);
    if (!parent) {
        return !type || (type.topLevel !== false);
    }
    if (!type || (parent.kind !== 'group') || parent.locked || parent.folded || !parent.registered) {
        return false;
    }
    const parentType = schema.types.get(parent.type);
    return (!parentType?.children || parentType.children.includes(typeName)) && (!type.parents || type.parents.includes(parent.type));
}

export function recentFirst(items, names) {
    const first = [];
    for (const name of names) {
        const item = items.find((x) => x.type.name === name);
        if (item && !first.includes(item)) {
            first.push(item);
        }
    }
    return { shown: [...first, ...items.filter((x) => !first.includes(x))], recent: first.length };
}

export function searchTypes(types, query) {
    const text = upperText(trimText(query));
    const words = text.split(WHITE_SPACE).filter((w) => w.length > 0);
    if (words.length === 0) {
        return types;
    }
    const ranked = [];
    types.forEach((type, order) => {
        const haystack = upperText([type.label, type.name, type.categoryLabel ?? type.category ?? '', ...(type.search ?? [])].join('\u0001'));
        if (words.every((word) => haystack.includes(word))) {
            const label = upperText(type.label);
            ranked.push({ type, order, rank: label === text ? 0 : (label.startsWith(text) ? 1 : 2) });
        }
    });
    return ranked.sort((a, b) => (a.rank - b.rank) || (a.order - b.order)).map((x) => x.type);
}

export function placeBeside(box, side, size, spacing, along) {
    switch (side) {
        case 'top':
            return { x: (along ?? centerOf(box).x) - (size.w / 2), y: box.y - spacing - size.h, w: size.w, h: size.h };
        case 'bottom':
            return { x: (along ?? centerOf(box).x) - (size.w / 2), y: box.y + box.h + spacing, w: size.w, h: size.h };
        case 'left':
            return { x: box.x - spacing - size.w, y: (along ?? centerOf(box).y) - (size.h / 2), w: size.w, h: size.h };
        default:
            return { x: box.x + box.w + spacing, y: (along ?? centerOf(box).y) - (size.h / 2), w: size.w, h: size.h };
    }
}

function isTreeBox(box) {
    return Boolean(box) && !box.attachment && (box.kind !== 'overlay');
}

function pushTo(map, key, value) {
    const list = map.get(key);
    if (list) {
        list.push(value);
    } else {
        map.set(key, [value]);
    }
}

export class DiagramTable {
    constructor(data) {
        this.set(data);
    }

    set(data) {
        this.version = data.version;
        this.boxes = new Map(data.boxes.map((b) => [b.id, b]));
        this.links = new Map(data.links.map((l) => [l.id, l]));
        this.root = data.root ?? null;
        this.hiddenCounts = data.hiddenCounts ?? {};
        this.carried = new Map(Object.entries(data.carried ?? {}));
        this.carriers = new Map();
        for (const [id, ids] of this.carried) {
            for (const other of ids) {
                pushTo(this.carriers, other, id);
            }
        }
        this.index();
    }

    apply(changes) {
        this.version = Math.max(this.version, changes.version);
        for (const id of changes.removed) {
            this.boxes.delete(id);
            this.links.delete(id);
        }
        for (const box of changes.boxes) {
            this.boxes.set(box.id, box);
        }
        for (const { id, labels } of changes.labels) {
            this.boxes.set(id, { ...this.boxes.get(id), labels });
        }
        for (const link of changes.links) {
            this.links.set(link.id, link);
        }
        this.root = changes.root ?? this.root;
        this.index();
    }

    parentBox(box) {
        return box.parent ? (this.boxes.get(box.parent) ?? (this.root?.id === box.parent ? this.root : null)) : null;
    }

    index() {
        this.children = new Map();
        this.linksByBox = new Map();
        for (const box of this.boxes.values()) {
            if (box.parent) {
                pushTo(this.children, box.parent, box.id);
            }
        }
        for (const link of this.links.values()) {
            for (const id of new Set([link.source, link.target, shownSource(link), shownTarget(link), drawnSource(link), drawnTarget(link)])) {
                pushTo(this.linksByBox, id, link);
            }
        }
    }

    descendants(id) {
        const result = [];
        const stack = [id];
        while (stack.length > 0) {
            for (const child of this.children.get(stack.pop()) ?? []) {
                result.push(child);
                stack.push(child);
            }
        }
        return result;
    }

    ancestors(id) {
        const result = [];
        let current = this.boxes.get(id)?.parent;
        while (this.boxes.has(current) && (result.length <= this.boxes.size)) {
            result.push(current);
            current = this.boxes.get(current)?.parent;
        }
        return result;
    }

    depth(id, memo) {
        const chain = [];
        let current = id;
        while (current && !memo.has(current) && (chain.length <= this.boxes.size)) {
            chain.push(current);
            current = this.boxes.get(current)?.parent;
        }
        let depth = memo.has(current) ? memo.get(current) + 1 : 0;
        for (let i = chain.length - 1; i >= 0; i--) {
            memo.set(chain[i], depth);
            depth += 1;
        }
        return memo.get(id);
    }

    holderFirst(id, selection, types, descends) {
        const element = this.boxes.get(id) ?? this.links.get(id);
        const above = this.boxes.has(id) ? this.ancestors(id) : this.sharedAncestors(element);
        const holders = above.filter((holder) => types.get(this.boxes.get(holder)?.type)?.selectsFirst && this.boxes.get(holder).selectable).reverse();
        let last = null;
        for (const holder of holders) {
            const chosen = selection.has(holder);
            if (chosen ? !(descends && (selection.size === 1)) : ![...selection].some((other) => this.isWithin(other, holder))) {
                return holder;
            }
            last = holder;
        }
        return element?.selectable ? id : (last ?? id);
    }

    sharedAncestors(link) {
        const above = new Set(this.ancestors(link?.source));
        return this.ancestors(link?.target).filter((id) => above.has(id));
    }

    isWithin(id, holder) {
        return (this.boxes.has(id) ? this.ancestors(id) : this.sharedAncestors(this.links.get(id))).includes(holder);
    }

    outermost(ids, selected) {
        const memo = new Map();
        const covered = (start) => {
            const chain = [];
            let found = false;
            for (let current = start; current && (chain.length <= this.boxes.size); current = this.boxes.get(current)?.parent) {
                if (memo.has(current)) {
                    found = memo.get(current);
                    break;
                }
                chain.push(current);
                if (selected.has(current)) {
                    found = true;
                    break;
                }
            }
            for (const visited of chain) {
                memo.set(visited, found);
            }
            return found;
        };
        return ids.filter((id) => !covered(this.boxes.get(id)?.parent));
    }

    ancestorsOf(ids) {
        const result = new Set();
        for (const id of ids) {
            for (let current = this.boxes.get(id)?.parent; current && !result.has(current); current = this.boxes.get(current)?.parent) {
                result.add(current);
            }
        }
        return result;
    }

    movingSet(roots) {
        const result = new Set();
        const seen = new Set();
        const stack = [];
        const visit = (start) => {
            stack.push(start);
            while (stack.length > 0) {
                const id = stack.pop();
                if (seen.has(id)) {
                    continue;
                }
                seen.add(id);
                const box = this.boxes.get(id);
                if (box) {
                    result.add(id);
                }
                const children = this.children.get(id) ?? [];
                for (let i = children.length - 1; i >= 0; i--) {
                    stack.push(children[i]);
                }
                if (isTreeBox(box)) {
                    for (const link of this.linksByBox.get(id) ?? []) {
                        if (link.tree && (link.source === id) && isTreeBox(this.boxes.get(link.target))) {
                            stack.push(link.target);
                        }
                    }
                }
                for (const next of this.carried.get(id) ?? []) {
                    stack.push(next);
                }
            }
        };
        for (const id of roots) {
            const box = this.boxes.get(id);
            for (const start of box?.kind === 'overlay' ? [...(box.members ?? []), ...(this.carried.get(id) ?? [])] : [id]) {
                visit(start);
            }
        }
        for (const box of this.boxes.values()) {
            if ((box.kind === 'overlay') && framesOnly(box, seen)) {
                result.add(box.id);
            }
        }
        return result;
    }

    linksOf(ids) {
        const result = new Set();
        for (const id of ids) {
            for (const link of this.linksByBox.get(id) ?? []) {
                result.add(link);
            }
        }
        return result;
    }

    parentOf(id) {
        for (const link of this.linksByBox.get(id) ?? []) {
            if (link.tree && (link.target === id) && (link.source !== id) && this.boxes.has(link.source)) {
                return { id: link.source, tree: true };
            }
        }
        const parent = this.boxes.get(id)?.parent;
        return parent && this.boxes.has(parent) ? { id: parent, tree: false } : null;
    }

    treeParent(id) {
        if (!isTreeBox(this.boxes.get(id))) {
            return null;
        }
        for (const link of this.linksByBox.get(id) ?? []) {
            if (link.tree && (link.target === id) && (link.source !== id) && isTreeBox(this.boxes.get(link.source))) {
                return link;
            }
        }
        return null;
    }

    treeRoot(id) {
        let current = id;
        const seen = new Set([id]);
        for (let link = this.treeParent(current); link && !seen.has(link.source); link = this.treeParent(current)) {
            current = link.source;
            seen.add(current);
        }
        return current;
    }

    treeChildren(id) {
        const result = [];
        for (const link of this.linksByBox.get(id) ?? []) {
            if (link.tree && (link.source === id) && (link.target !== id) && this.boxes.has(link.target) && !result.includes(link.target)) {
                result.push(link.target);
            }
        }
        return result;
    }

    orderBoxes(ids, keep) {
        const items = [];
        for (const id of ids) {
            const box = this.boxes.get(id);
            if (box && (box.selectable || (id === keep))) {
                items.push({ id, x: box.x + (box.w / 2), y: box.y + (box.h / 2) });
            }
        }
        return readingOrder(items);
    }

    familyTarget(id, name) {
        const parent = this.parentOf(id);
        if (name === 'SelectParent') {
            return parent && this.boxes.get(parent.id)?.selectable ? parent.id : null;
        }
        if (name === 'SelectFirstChild') {
            const tree = this.orderBoxes(this.treeChildren(id));
            return (tree.length > 0 ? tree : this.orderBoxes(this.children.get(id) ?? []))[0] ?? null;
        }
        let siblings;
        if (parent?.tree) {
            siblings = this.treeChildren(parent.id);
        } else if (parent) {
            siblings = this.children.get(parent.id) ?? [];
        } else {
            siblings = [...this.boxes.keys()].filter((box) => !this.parentOf(box));
        }
        const order = this.orderBoxes(siblings, id);
        const index = order.indexOf(id);
        const at = index + (name === 'SelectNextSibling' ? 1 : -1);
        return (index >= 0) && (at >= 0) && (at < order.length) ? order[at] : null;
    }

    linkMiddle(link) {
        const source = this.boxes.get(shownSource(link));
        const target = this.boxes.get(shownTarget(link));
        return source && target ? { x: ((source.x + (source.w / 2)) + (target.x + (target.w / 2))) / 2, y: ((source.y + (source.h / 2)) + (target.y + (target.h / 2))) / 2 } : null;
    }

    tabOrder(keep) {
        const items = new Map();
        for (const box of this.boxes.values()) {
            pushTo(items, box.parent && this.boxes.has(box.parent) ? box.parent : null, { id: box.id, x: box.x + (box.w / 2), y: box.y + (box.h / 2) });
        }
        for (const link of this.links.values()) {
            const middle = link.selectable || (link.id === keep) ? this.linkMiddle(link) : null;
            if (middle) {
                const above = new Set(this.ancestors(shownSource(link)));
                pushTo(items, this.ancestors(shownTarget(link)).find((id) => above.has(id)) ?? null, { id: link.id, x: middle.x, y: middle.y });
            }
        }
        const order = [];
        const visit = (key) => {
            for (const id of readingOrder(items.get(key) ?? [])) {
                const box = this.boxes.get(id);
                if (!box || box.selectable || (id === keep)) {
                    order.push(id);
                }
                if (box) {
                    visit(id);
                }
            }
        };
        visit(null);
        return order;
    }

    neighborOf(selected, center, direction) {
        const first = selected.find((id) => this.boxes.has(id));
        const link = first ? null : selected.map((id) => this.links.get(id)).find(Boolean);
        const ranks = new Map();
        const excluded = new Set();
        let from;
        if (first) {
            from = this.boxes.get(first);
            excluded.add(first);
            for (const id of [...this.ancestors(first), ...this.descendants(first)]) {
                excluded.add(id);
            }
            for (const item of this.linksByBox.get(first) ?? []) {
                const source = shownSource(item);
                const target = shownTarget(item);
                if ((source === first) && (target !== first)) {
                    ranks.set(target, 0);
                } else if ((target === first) && (source !== first) && !ranks.has(source)) {
                    ranks.set(source, 1);
                }
            }
        } else if (link) {
            const middle = this.linkMiddle(link);
            if (!middle) {
                return null;
            }
            from = { x: middle.x, y: middle.y, w: 0, h: 0 };
            ranks.set(shownSource(link), 2);
            ranks.set(shownTarget(link), 2);
        } else if (selected.length === 0) {
            from = { x: center.x, y: center.y, w: 0, h: 0 };
        } else {
            return null;
        }
        const linked = [];
        const all = [];
        for (const box of this.boxes.values()) {
            if (box.selectable && !excluded.has(box.id)) {
                const candidate = { id: box.id, x: box.x, y: box.y, w: box.w, h: box.h };
                all.push(candidate);
                if (ranks.has(box.id)) {
                    linked.push({ ...candidate, rank: ranks.get(box.id) });
                }
            }
        }
        return neighborInDirection(from, linked, direction, true) ?? neighborInDirection(from, all, direction);
    }

    countOfType(type) {
        let count = this.hiddenCounts[type] ?? 0;
        for (const box of this.boxes.values()) {
            if (box.registered && (box.type === type)) {
                count++;
            }
        }
        return count;
    }

    innerBounds(id, padding) {
        const children = (this.children.get(id) ?? []).map((child) => this.boxes.get(child)).filter((b) => b && !b.attachment);
        const hidden = this.boxes.get(id)?.hiddenBounds;
        if (hidden) {
            children.push({ x: hidden[0], y: hidden[1], w: hidden[2] - hidden[0], h: hidden[3] - hidden[1] });
        }
        if (children.length === 0) {
            return null;
        }
        const [left, top, right, bottom] = padding ?? [0, 0, 0, 0];
        return {
            left: Math.min(...children.map((b) => b.x)) - left,
            top: Math.min(...children.map((b) => b.y)) - top,
            right: Math.max(...children.map((b) => b.x + b.w)) + right,
            bottom: Math.max(...children.map((b) => b.y + b.h)) + bottom,
        };
    }
}

function svg(name, attributes) {
    const element = document.createElementNS(SVG_NS, name);
    for (const [key, value] of Object.entries(attributes ?? {})) {
        element.setAttribute(key, String(value));
    }
    return element;
}

function iconUses(type, attributes) {
    if (!type.darkIcon) {
        return [svg('use', { href: `#${type.icon}`, ...attributes })];
    }
    return [
        svg('use', { class: 'mussel-diagram-icon-light', href: `#${type.icon}`, ...attributes }),
        svg('use', { class: 'mussel-diagram-icon-dark', href: `#${type.icon}-dark`, ...attributes }),
    ];
}

function shapeElement(type, bounds, attributes) {
    const { x, y, w, h } = bounds;
    switch (type?.shape) {
        case 'ellipse':
            return svg('ellipse', { ...attributes, cx: x + (w / 2), cy: y + (h / 2), rx: w / 2, ry: h / 2 });
        case 'diamond':
            return svg('polygon', { ...attributes, points: `${x + (w / 2)},${y} ${x + w},${y + (h / 2)} ${x + (w / 2)},${y + h} ${x},${y + (h / 2)}` });
        case 'path':
            if (type.path) {
                return svg('path', { ...attributes, class: `${attributes.class ?? ''} mussel-diagram-shape-path`.trim(), d: type.path, transform: `translate(${x} ${y}) scale(${w} ${h})` });
            }
            break;
        default:
            break;
    }
    const radius = limitRadius(type?.radius, w, h);
    return svg('rect', { ...attributes, x, y, width: w, height: h, ...(radius > 0 ? { rx: radius } : {}) });
}

export function linePoints(points, form) {
    if ((form !== 'curved') || (points.length !== 4)) {
        return points;
    }
    const line = [];
    for (let i = 0; i <= CURVE_STEPS; i++) {
        const t = i / CURVE_STEPS;
        const u = 1 - t;
        const a = u * u * u;
        const b = 3 * u * u * t;
        const c = 3 * u * t * t;
        const d = t * t * t;
        line.push({
            x: (a * points[0].x) + (b * points[1].x) + (c * points[2].x) + (d * points[3].x),
            y: (a * points[0].y) + (b * points[1].y) + (c * points[2].y) + (d * points[3].y),
        });
    }
    return line;
}

function pointOn(from, to, t) {
    const dx = to.x - from.x;
    const dy = to.y - from.y;
    const length = Math.sqrt((dx * dx) + (dy * dy));
    return { x: from.x + (dx * t), y: from.y + (dy * t), tx: dx / length, ty: dy / length };
}

export function pointAlong(points, placement, distance, ratio = 0.5) {
    if (points.length === 0) {
        return { x: 0, y: 0, tx: 0, ty: 0 };
    }
    const lengths = [];
    let total = 0;
    for (let i = 1; i < points.length; i++) {
        const dx = points[i].x - points[i - 1].x;
        const dy = points[i].y - points[i - 1].y;
        lengths.push(Math.sqrt((dx * dx) + (dy * dy)));
        total += lengths[i - 1];
    }
    let at = placement === 'source' ? Math.min(distance, total) : (placement === 'target' ? Math.max(total - distance, 0) : total * ratio);
    let last = -1;
    for (let i = 1; i < points.length; i++) {
        const length = lengths[i - 1];
        if (length <= 0) {
            continue;
        }
        if (at <= length) {
            return pointOn(points[i - 1], points[i], at / length);
        }
        at -= length;
        last = i;
    }
    return last < 0 ? { x: points[0].x, y: points[0].y, tx: 0, ty: 0 } : pointOn(points[last - 1], points[last], 1);
}

export function linkLabelOffset(placement, side, tx, ty, width, height) {
    const reach = (x, y) => ((width / 2) * Math.abs(x)) + ((height / 2) * Math.abs(y));
    const sign = placement === 'source' ? 1 : (placement === 'target' ? -1 : 0);
    const along = sign * reach(tx, ty);
    const offset = { x: tx * along, y: ty * along };
    if (side === 'beside') {
        const flip = Math.abs(tx) >= Math.abs(ty) ? (tx > 0) : (ty > 0);
        const nx = flip ? ty : -ty;
        const ny = flip ? -tx : tx;
        const away = reach(nx, ny) + LINK_LABEL_GAP;
        offset.x += nx * away;
        offset.y += ny * away;
    }
    return offset;
}

function linkLabelTransform(offset) {
    return `translate(${formatNumber(offset.x)},${formatNumber(offset.y)})`;
}

export function translateOf(value) {
    const inside = (value ?? '').startsWith('translate(') ? value.slice(10, value.indexOf(')')).split(',') : [];
    return { x: Number(inside[0]) || 0, y: Number(inside[1]) || 0 };
}

export function routePoints(path) {
    return (path ?? '').replace(/[MLCQ]/g, ' ').trim().split(' ').filter((pair) => pair.length > 0).map((pair) => {
        const [x, y] = pair.split(',');
        return { x: Number(x), y: Number(y) };
    });
}

export function nearestAlong(points, x, y) {
    let best = { x: points[0]?.x ?? 0, y: points[0]?.y ?? 0, distance: 0 };
    let bestSquare = Number.POSITIVE_INFINITY;
    let walked = 0;
    for (let i = 1; i < points.length; i++) {
        const a = points[i - 1];
        const b = points[i];
        const dx = b.x - a.x;
        const dy = b.y - a.y;
        const square = (dx * dx) + (dy * dy);
        const length = Math.sqrt(square);
        const t = square > 0 ? Math.min(Math.max((((x - a.x) * dx) + ((y - a.y) * dy)) / square, 0), 1) : 0;
        const px = a.x + (dx * t);
        const py = a.y + (dy * t);
        const away = ((x - px) * (x - px)) + ((y - py) * (y - py));
        if (away < bestSquare) {
            bestSquare = away;
            best = { x: px, y: py, distance: walked + (length * t) };
        }
        walked += length;
    }
    return { ...best, total: walked };
}

export function labelAlong(placement, distance, total) {
    if (placement === 'source') {
        return Math.round(distance * 100) / 100;
    }
    if (placement === 'target') {
        return Math.round((total - distance) * 100) / 100;
    }
    return total > 0 ? Math.round((distance / total) * 10000) / 10000 : 0.5;
}

function movedPoint(line, group) {
    const placement = group.getAttribute('data-placement') ?? 'middle';
    const along = Number(group.getAttribute('data-along')) || 0;
    return placement === 'middle' ? pointAlong(line, 'middle', 0, Math.min(Math.max(along, 0), 1)) : pointAlong(line, placement, Math.max(along, 0));
}

export function applyEntry(table, id, change) {
    const current = table.get(id);
    if (current === undefined) {
        return null;
    }
    table.set(id, { ...current, ...change });
    return new Map([[id, current]]);
}

function shiftBox(box, dx, dy) {
    const moved = { ...box, x: box.x + dx, y: box.y + dy };
    if (box.hiddenBounds) {
        const [left, top, right, bottom] = box.hiddenBounds;
        moved.hiddenBounds = [left + dx, top + dy, right + dx, bottom + dy];
    }
    return moved;
}

export function scrollToShow(scrollTop, viewHeight, top, height) {
    if (top < scrollTop) {
        return top;
    }
    return top + height > scrollTop + viewHeight ? top + height - viewHeight : scrollTop;
}

export function changedSelection(ids, sent) {
    const list = [...ids];
    return sent && (list.length === sent.size) && list.every((id) => sent.has(id)) ? null : list;
}

export function writeAttribute(written, element, attribute, value, saved) {
    let entry = written.get(element);
    if (!entry) {
        entry = new Map();
        written.set(element, entry);
    }
    const before = saved.get(element);
    const previous = entry.has(attribute) ? entry.get(attribute) : before?.get(attribute);
    if (previous !== undefined) {
        const shown = element.getAttribute(attribute);
        if (shown !== previous) {
            before?.set(attribute, shown);
        }
    }
    const text = before?.get(attribute)?.endsWith(WRITTEN_MARK) ? value + WRITTEN_MARK : value;
    entry.set(attribute, text);
    element.setAttribute(attribute, text);
}

export function markWritten(element, attribute) {
    const value = element.getAttribute(attribute);
    if ((value === null) || !DRAWN_ATTRIBUTES.includes(attribute) || value.endsWith(WRITTEN_MARK)) {
        return value;
    }
    element.setAttribute(attribute, value + WRITTEN_MARK);
    return value + WRITTEN_MARK;
}

export function restoreUnchanged(entry, later) {
    for (const [element, attributes] of entry.written) {
        for (const [attribute, value] of attributes) {
            if ((value === null) || !DRAWN_ATTRIBUTES.includes(attribute)) {
                continue;
            }
            const before = entry.saved.get(element).get(attribute);
            if (element.getAttribute(attribute) === value) {
                setOrRemove(element, attribute, before);
            }
            for (const saved of later) {
                if (saved.get(element)?.get(attribute) === value) {
                    saved.get(element).set(attribute, before);
                }
            }
        }
    }
}

function setOrRemove(element, attribute, value) {
    if (value === null) {
        element.removeAttribute(attribute);
    } else {
        element.setAttribute(attribute, value);
    }
}

export function restore(saved, written) {
    for (const [element, value] of saved) {
        const current = written.get(element);
        if (!current || changedSince(element, value, current)) {
            continue;
        }
        for (const [attribute, old] of value) {
            setOrRemove(element, attribute, old);
        }
    }
}

export function restoreTexts(texts, written) {
    for (const [node, text] of texts ?? []) {
        if (node.nodeValue === written.get(node)) {
            node.nodeValue = text;
        }
    }
}

export function keepWritten(entry, later) {
    for (const [element, attributes] of entry.written) {
        if (later.has(element)) {
            continue;
        }
        let rendered = false;
        for (const [attribute, value] of attributes) {
            rendered ||= element.getAttribute(attribute) !== value;
        }
        if (!rendered) {
            continue;
        }
        const saved = entry.saved.get(element);
        for (const [attribute, value] of attributes) {
            saved?.set(attribute, element.getAttribute(attribute));
            setOrRemove(element, attribute, value);
        }
    }
    for (const pair of entry.texts ?? []) {
        const written = entry.writtenTexts.get(pair[0]);
        if (!later.has(pair[0]) && (pair[0].nodeValue !== written)) {
            pair[1] = pair[0].nodeValue;
            pair[0].nodeValue = written;
        }
    }
}

export function revertSaved(saved, entry) {
    for (const [element, attributes] of entry.written) {
        const current = saved.get(element);
        for (const [attribute, value] of current ? attributes : []) {
            if (current.get(attribute) === value) {
                current.set(attribute, entry.saved.get(element).get(attribute));
            }
        }
    }
}

export function firstById(elements, key) {
    const found = new Map();
    for (const element of elements) {
        const id = element.dataset[key];
        if (!found.has(id)) {
            found.set(id, element);
        }
    }
    return found;
}

export function settleWritten(entries, dragged) {
    const later = new Set(dragged?.keys());
    for (let i = entries.length - 1; i >= 0; i--) {
        const entry = entries[i];
        if (!entry.sent || (entry.version !== null)) {
            keepWritten(entry, later);
        }
        for (const element of entry.written.keys()) {
            later.add(element);
        }
        for (const node of entry.writtenTexts.keys()) {
            later.add(node);
        }
    }
}

function changedSince(element, value, current) {
    for (const attribute of value.keys()) {
        if (current.has(attribute) && (element.getAttribute(attribute) !== current.get(attribute))) {
            return true;
        }
    }
    return false;
}

const EXPORT_PROPERTIES = [
    ['fill', true, '#000000'],
    ['fill-opacity', true, '1'],
    ['fill-rule', true, 'nonzero'],
    ['stroke', true, 'none'],
    ['stroke-width', true, '1px'],
    ['stroke-dasharray', true, 'none'],
    ['stroke-dashoffset', true, '0px'],
    ['stroke-opacity', true, '1'],
    ['stroke-linecap', true, 'butt'],
    ['stroke-linejoin', true, 'miter'],
    ['font-family', true, null],
    ['font-size', true, null],
    ['font-weight', true, '400'],
    ['font-style', true, 'normal'],
    ['letter-spacing', true, 'normal'],
    ['text-anchor', true, 'start'],
    ['visibility', true, 'visible'],
    ['color', true, null],
    ['opacity', false, '1'],
];
const EXPORT_HTML_PROPERTIES = ['display', 'box-sizing', 'width', 'height', 'margin', 'padding', 'border', 'border-radius', 'background-color', 'color', 'font-family', 'font-size', 'font-weight', 'font-style', 'line-height', 'text-align', 'white-space', 'overflow', 'opacity'];
const EXPORT_KEPT_ATTRIBUTES = new Set(['data-id', 'data-type']);
const EXPORT_DEFINITIONS = 'defs, marker, symbol, clipPath, mask, pattern, linearGradient, radialGradient, filter';
const EXPORT_MARKS = ['data-selected', 'data-pending', 'data-candidate', 'data-drop-target', 'data-not-allowed', 'data-editing', 'data-split-target', 'data-reconnecting'];
const EXPORT_MARKER_COLOR = 'var(--mussel-diagram-marker-color, var(--mussel-diagram-link-color))';
const EXPORT_CLIP = 'mussel-diagram-export-clip';
const EXPORT_REACH = 32;
const EXPORT_PARTS = `${ELEMENT_SELECTOR}, .mussel-diagram-badge-set`;
const PATH_COMMANDS = 'MmLlHhVvCcSsQqTtAaZz';
const PATH_PARAMETERS = { M: 2, L: 2, H: 1, V: 1, C: 6, S: 4, Q: 4, T: 2, A: 7, Z: 0 };
const PATH_NUMBER = /[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?/y;
const PATH_SEPARATORS = ' \t\n\f\r,';

export function exportArea(box, margin) {
    const pad = Math.max(0, margin);
    return { x: box.x - pad, y: box.y - pad, width: box.width + (pad * 2), height: box.height + (pad * 2) };
}

export function isOutside(box, area, reach) {
    return ((box.x + box.width) < (area.x - reach)) || (box.x > (area.x + area.width + reach))
        || ((box.y + box.height) < (area.y - reach)) || (box.y > (area.y + area.height + reach));
}

export function cleanExport(clone, overlays) {
    clone.querySelector('.mussel-diagram-grid')?.remove();
    clone.querySelector('.mussel-diagram-pages')?.remove();
    for (const element of clone.querySelectorAll('.mussel-diagram-link-hit, .mussel-diagram-group-hit, .mussel-diagram-button, title')) {
        element.remove();
    }
    if (!overlays || clone.hasAttribute('data-picking')) {
        clone.removeAttribute('data-highlighting');
    }
    if (!overlays) {
        clone.querySelector('.mussel-diagram-badges')?.remove();
        for (const element of clone.querySelectorAll('[class*="mussel-diagram-state-"], .mussel-diagram-error, .mussel-diagram-warning, .mussel-diagram-mismatched')) {
            for (const name of [...element.classList]) {
                if (name.startsWith('mussel-diagram-state-') || (name === 'mussel-diagram-error') || (name === 'mussel-diagram-warning') || (name === 'mussel-diagram-mismatched')) {
                    element.classList.remove(name);
                }
            }
        }
        for (const element of clone.querySelectorAll('[style*="--mussel-diagram-override-"]')) {
            for (const name of [...element.style]) {
                if (name.startsWith('--mussel-diagram-override-')) {
                    element.style.removeProperty(name);
                }
            }
        }
    }
    for (const name of EXPORT_MARKS) {
        for (const element of clone.querySelectorAll(`[${name}]`)) {
            element.removeAttribute(name);
        }
    }
}

function keepExported(viewport, ids) {
    for (const element of viewport.querySelectorAll(EXPORT_PARTS)) {
        if (!ids.has(element.getAttribute(element.classList.contains('mussel-diagram-badge-set') ? 'data-for' : 'data-id'))) {
            element.remove();
        }
    }
}

function measureExport(viewport, elementsOnly) {
    const layer = elementsOnly ? viewport.querySelector(':scope > .mussel-diagram-background') : null;
    if (!layer) {
        return viewport.getBBox();
    }
    const next = layer.nextSibling;
    layer.remove();
    const box = viewport.getBBox();
    viewport.insertBefore(layer, next);
    return box;
}

function cullExport(viewport, area) {
    const base = viewport.getCTM()?.inverse();
    if (!base) {
        return;
    }
    const outside = [];
    for (const element of viewport.querySelectorAll(EXPORT_PARTS)) {
        const matrix = element.getCTM();
        if (matrix && isOutside(transformBox(element.getBBox(), base.multiply(matrix)), area, EXPORT_REACH)) {
            outside.push(element);
        }
    }
    for (const element of outside) {
        element.remove();
    }
}

function transformBox(box, matrix) {
    const points = [[box.x, box.y], [box.x + box.width, box.y], [box.x, box.y + box.height], [box.x + box.width, box.y + box.height]]
        .map(([x, y]) => new DOMPoint(x, y).matrixTransform(matrix));
    const xs = points.map((point) => point.x);
    const ys = points.map((point) => point.y);
    const left = Math.min(...xs);
    const top = Math.min(...ys);
    return { x: left, y: top, width: Math.max(...xs) - left, height: Math.max(...ys) - top };
}

function normalizeFamily(name) {
    return name.trim().replace(/^['"]|['"]$/g, '').toLowerCase();
}

function localUrl(value) {
    return value.replace(/url\(\s*(['"]?)[^#'")]*#([^'")]+)\1\s*\)/g, 'url(#$2)');
}

export function parseColor(text) {
    const value = String(text).trim().toLowerCase();
    if (value === 'transparent') {
        return { r: 0, g: 0, b: 0, a: 0 };
    }
    const hexMatch = /^#([0-9a-f]+)$/.exec(value);
    if (hexMatch) {
        let digits = hexMatch[1];
        if ((digits.length === 3) || (digits.length === 4)) {
            digits = [...digits].map((digit) => digit + digit).join('');
        }
        if ((digits.length !== 6) && (digits.length !== 8)) {
            return null;
        }
        const channel = (index) => parseInt(digits.slice(index, index + 2), 16);
        return { r: channel(0), g: channel(2), b: channel(4), a: digits.length === 8 ? channel(6) / 255 : 1 };
    }
    const functionMatch = /^rgba?\(([^)]*)\)$/.exec(value);
    if (!functionMatch) {
        return null;
    }
    const parts = functionMatch[1].split(/[\s,/]+/).filter((part) => part !== '');
    if ((parts.length < 3) || (parts.length > 4)) {
        return null;
    }
    const channel = (part) => (part.endsWith('%') ? parseFloat(part) * 2.55 : parseFloat(part));
    const opacity = parts.length === 4 ? (parts[3].endsWith('%') ? parseFloat(parts[3]) / 100 : parseFloat(parts[3])) : 1;
    const color = { r: channel(parts[0]), g: channel(parts[1]), b: channel(parts[2]), a: opacity };
    if (![color.r, color.g, color.b, color.a].every(Number.isFinite)) {
        return null;
    }
    const limit = (number, high) => Math.min(high, Math.max(0, number));
    return { r: limit(color.r, 255), g: limit(color.g, 255), b: limit(color.b, 255), a: limit(color.a, 1) };
}

export function hexColor(color) {
    return `#${[color.r, color.g, color.b].map((channel) => Math.round(Math.min(255, Math.max(0, channel))).toString(16).padStart(2, '0')).join('').toUpperCase()}`;
}

export function exportPaint(value, current, read) {
    if ((value === '') || (value === 'none') || value.startsWith('url(') || value.startsWith('context-')) {
        return { value, opacity: 1 };
    }
    const color = read(value.toLowerCase() === 'currentcolor' ? current : value);
    if (color === null) {
        return { value, opacity: 1 };
    }
    return color.a > 0 ? { value: hexColor(color), opacity: color.a } : { value: 'none', opacity: 1 };
}

export function exportOpacity(value) {
    return String(Math.round(value * 1000) / 1000);
}

function colorReader() {
    const colors = new Map();
    let context = null;
    const probe = (value) => {
        if (context === null) {
            const canvas = document.createElement('canvas');
            canvas.width = 1;
            canvas.height = 1;
            context = canvas.getContext('2d', { willReadFrequently: true });
        }
        context.clearRect(0, 0, 1, 1);
        context.fillStyle = value;
        context.fillRect(0, 0, 1, 1);
        const data = context.getImageData(0, 0, 1, 1).data;
        return { r: data[0], g: data[1], b: data[2], a: data[3] / 255 };
    };
    return (value) => {
        if (!colors.has(value)) {
            colors.set(value, parseColor(value) ?? (CSS.supports('color', value) ? probe(value) : null));
        }
        return colors.get(value);
    };
}

function exportValues(style, read) {
    const values = new Map();
    for (const [name] of EXPORT_PROPERTIES) {
        values.set(name, localUrl(style.getPropertyValue(name)));
    }
    for (const kind of ['fill', 'stroke']) {
        const paint = exportPaint(values.get(kind), style.color, read);
        const opacity = parseFloat(values.get(`${kind}-opacity`));
        values.set(kind, paint.value);
        values.set(`${kind}-opacity`, exportOpacity(paint.opacity * (Number.isFinite(opacity) ? opacity : 1)));
    }
    const color = read(values.get('color'));
    if (color !== null) {
        values.set('color', hexColor(color));
    }
    return values;
}

function placeBaselines(root) {
    const shifts = new Map();
    const moves = [];
    for (const text of root.querySelectorAll('text, tspan')) {
        if ((text.localName === 'text') || text.hasAttribute('y')) {
            const shift = baselineShift(getComputedStyle(text), shifts);
            if (shift !== 0) {
                moves.push([text, shift]);
            }
        }
    }
    for (const [text, shift] of moves) {
        const list = text.y.baseVal;
        const values = list.numberOfItems === 0 ? [0] : Array.from({ length: list.numberOfItems }, (_, index) => list.getItem(index).value);
        text.setAttribute('y', values.map((value) => formatNumber(value + shift)).join(' '));
    }
    for (const element of [root, ...root.querySelectorAll('[dominant-baseline]')]) {
        element.removeAttribute('dominant-baseline');
    }
}

function baselineShift(style, shifts) {
    const baseline = style.dominantBaseline;
    if (!baseline || (baseline === 'auto') || (baseline === 'alphabetic')) {
        return 0;
    }
    const key = `${style.fontStyle} ${style.fontWeight} ${style.fontStretch} ${style.fontSize} ${style.fontFamily}|${baseline}`;
    if (!shifts.has(key)) {
        const probe = svg('svg', { width: 0, height: 0 });
        probe.style.cssText = 'position:absolute;left:-100000px;top:0;visibility:hidden';
        const make = (value) => {
            const text = svg('text');
            text.style.fontFamily = style.fontFamily;
            text.style.fontSize = style.fontSize;
            text.style.fontWeight = style.fontWeight;
            text.style.fontStyle = style.fontStyle;
            text.style.fontStretch = style.fontStretch;
            text.style.dominantBaseline = value;
            text.textContent = 'Hg';
            probe.append(text);
            return text;
        };
        const shifted = make(baseline);
        const plain = make('alphabetic');
        document.body.append(probe);
        shifts.set(key, shifted.getBBox().y - plain.getBBox().y);
        probe.remove();
    }
    return shifts.get(key);
}

export function pathSegments(d) {
    const segments = [];
    let index = 0;
    let command = '';
    let previous = '';
    let x = 0;
    let y = 0;
    let startX = 0;
    let startY = 0;
    let controlX = 0;
    let controlY = 0;
    const skip = () => {
        while ((index < d.length) && PATH_SEPARATORS.includes(d[index])) {
            index++;
        }
    };
    const number = () => {
        skip();
        PATH_NUMBER.lastIndex = index;
        const match = PATH_NUMBER.exec(d);
        if (match === null) {
            return null;
        }
        index = PATH_NUMBER.lastIndex;
        return Number(match[0]);
    };
    const flag = () => {
        skip();
        const ch = d[index];
        if ((ch !== '0') && (ch !== '1')) {
            return null;
        }
        index++;
        return ch === '1' ? 1 : 0;
    };
    skip();
    while (index < d.length) {
        if (PATH_COMMANDS.includes(d[index])) {
            command = d[index];
            index++;
        } else if ((command === '') || (command === 'Z') || (command === 'z')) {
            break;
        }
        const upper = command.toUpperCase();
        const values = [];
        for (let i = 0; i < PATH_PARAMETERS[upper]; i++) {
            const value = (upper === 'A') && ((i === 3) || (i === 4)) ? flag() : number();
            if (value === null) {
                return segments;
            }
            values.push(value);
        }
        const relative = command !== upper;
        const originX = relative ? x : 0;
        const originY = relative ? y : 0;
        switch (upper) {
            case 'M':
                x = originX + values[0];
                y = originY + values[1];
                startX = x;
                startY = y;
                segments.push({ type: 'M', values: [x, y] });
                command = relative ? 'l' : 'L';
                break;
            case 'L':
                x = originX + values[0];
                y = originY + values[1];
                segments.push({ type: 'L', values: [x, y] });
                break;
            case 'H':
                x = originX + values[0];
                segments.push({ type: 'L', values: [x, y] });
                break;
            case 'V':
                y = originY + values[0];
                segments.push({ type: 'L', values: [x, y] });
                break;
            case 'C':
            case 'S': {
                const reflect = (upper === 'S') && ((previous === 'C') || (previous === 'S'));
                const first = upper === 'C'
                    ? [originX + values[0], originY + values[1]]
                    : [reflect ? (2 * x) - controlX : x, reflect ? (2 * y) - controlY : y];
                const rest = upper === 'C' ? values.slice(2) : values;
                const curve = [first[0], first[1], originX + rest[0], originY + rest[1], originX + rest[2], originY + rest[3]];
                segments.push({ type: 'C', values: curve });
                controlX = curve[2];
                controlY = curve[3];
                x = curve[4];
                y = curve[5];
                break;
            }
            case 'Q':
            case 'T': {
                const reflect = (upper === 'T') && ((previous === 'Q') || (previous === 'T'));
                const control = upper === 'Q'
                    ? [originX + values[0], originY + values[1]]
                    : [reflect ? (2 * x) - controlX : x, reflect ? (2 * y) - controlY : y];
                const end = upper === 'Q' ? values.slice(2) : values;
                const curve = [control[0], control[1], originX + end[0], originY + end[1]];
                segments.push({ type: 'Q', values: curve });
                controlX = curve[0];
                controlY = curve[1];
                x = curve[2];
                y = curve[3];
                break;
            }
            case 'A':
                x = originX + values[5];
                y = originY + values[6];
                segments.push({ type: 'A', values: [Math.abs(values[0]), Math.abs(values[1]), values[2], values[3], values[4], x, y] });
                break;
            default:
                segments.push({ type: 'Z', values: [] });
                x = startX;
                y = startY;
                break;
        }
        previous = upper;
        skip();
    }
    return segments;
}

export function transformPath(d, m) {
    const point = (px, py) => `${formatNumber((m.a * px) + (m.c * py) + m.e)},${formatNumber((m.b * px) + (m.d * py) + m.f)}`;
    const mirrored = ((m.a * m.d) - (m.b * m.c)) < 0;
    let text = '';
    let x = 0;
    let y = 0;
    let startX = 0;
    let startY = 0;
    for (const { type, values } of pathSegments(d)) {
        if (type === 'Z') {
            text += 'Z';
            x = startX;
            y = startY;
            continue;
        }
        const endX = values[values.length - 2];
        const endY = values[values.length - 1];
        if (type !== 'A') {
            const points = [];
            for (let i = 0; i < values.length; i += 2) {
                points.push(point(values[i], values[i + 1]));
            }
            text += `${type}${points.join(' ')}`;
        } else if ((endX !== x) || (endY !== y)) {
            const arc = arcShape(values[0], values[1], values[2], m);
            text += `A${formatNumber(arc.rx)},${formatNumber(arc.ry)} ${formatNumber(arc.rotation)} ${values[3]} ${mirrored ? 1 - values[4] : values[4]} ${point(endX, endY)}`;
        }
        if (type === 'M') {
            startX = endX;
            startY = endY;
        }
        x = endX;
        y = endY;
    }
    return text;
}

function arcShape(rx, ry, rotation, m) {
    const angle = rotation * Math.PI / 180;
    const cos = Math.cos(angle);
    const sin = Math.sin(angle);
    const a = ((m.a * cos) + (m.c * sin)) * rx;
    const b = ((m.b * cos) + (m.d * sin)) * rx;
    const c = ((m.c * cos) - (m.a * sin)) * ry;
    const d = ((m.d * cos) - (m.b * sin)) * ry;
    const e = (a + d) / 2;
    const f = (a - d) / 2;
    const g = (b + c) / 2;
    const h = (b - c) / 2;
    const q = Math.hypot(e, h);
    const r = Math.hypot(f, g);
    return { rx: q + r, ry: Math.abs(q - r), rotation: (Math.atan2(g, f) + Math.atan2(h, e)) * 90 / Math.PI };
}

function flattenStrokes(root) {
    for (const path of root.querySelectorAll('path[transform]')) {
        const list = path.transform.baseVal;
        let matrix = new DOMMatrix();
        for (let i = 0; i < list.numberOfItems; i++) {
            matrix = matrix.multiply(list.getItem(i).matrix);
        }
        if (((matrix.a !== 1) || (matrix.b !== 0) || (matrix.c !== 0) || (matrix.d !== 1)) && (getComputedStyle(path).vectorEffect === 'non-scaling-stroke')) {
            path.setAttribute('d', transformPath(path.getAttribute('d') ?? '', matrix));
            path.removeAttribute('transform');
        }
    }
    for (const element of [root, ...root.querySelectorAll('[vector-effect]')]) {
        element.removeAttribute('vector-effect');
    }
}

function renameIds(root, suffix) {
    const names = new Map();
    for (const element of root.querySelectorAll('[id]')) {
        const id = element.getAttribute('id');
        names.set(id, `${id}${suffix}`);
        element.setAttribute('id', `${id}${suffix}`);
    }
    if (names.size === 0) {
        return;
    }
    for (const element of [root, ...root.querySelectorAll('*')]) {
        for (const attribute of [...element.attributes]) {
            const value = attribute.value;
            if (!value.includes('#')) {
                continue;
            }
            let next = value.replace(/url\(\s*(['"]?)#([^'")\s]+)\1\s*\)/g, (whole, quote, id) => (names.has(id) ? `url(#${names.get(id)})` : whole));
            if (((attribute.name === 'href') || (attribute.name === 'xlink:href')) && next.startsWith('#') && names.has(next.slice(1))) {
                next = `#${names.get(next.slice(1))}`;
            }
            if (next !== value) {
                element.setAttribute(attribute.name, next);
            }
        }
    }
}

function inlineIcons(clone) {
    const symbols = new Map([...clone.querySelectorAll('symbol[id]')].map((symbol) => [symbol.getAttribute('id'), symbol]));
    let copy = 0;
    for (const use of [...clone.querySelectorAll('use')]) {
        const href = use.getAttribute('href') ?? use.getAttribute('xlink:href') ?? '';
        const symbol = href.startsWith('#') ? symbols.get(href.slice(1)) : null;
        if (!symbol || use.closest('symbol')) {
            continue;
        }
        const inner = document.createElementNS(SVG_NS, 'svg');
        for (const name of ['x', 'y', 'width', 'height', 'class']) {
            const value = use.getAttribute(name);
            if (value !== null) {
                inner.setAttribute(name, value);
            }
        }
        for (const name of ['viewBox', 'preserveAspectRatio']) {
            const value = symbol.getAttribute(name);
            if (value !== null) {
                inner.setAttribute(name, value);
            }
        }
        for (const child of symbol.childNodes) {
            inner.append(child.cloneNode(true));
        }
        copy++;
        renameIds(inner, `-e${copy}`);
        use.replaceWith(inner);
    }
    for (const symbol of symbols.values()) {
        symbol.remove();
    }
    const ids = new Set([...clone.querySelectorAll('[id]')].map((element) => element.getAttribute('id')));
    for (const use of [...clone.querySelectorAll('use')]) {
        const href = use.getAttribute('href') ?? use.getAttribute('xlink:href') ?? '';
        if (!href.startsWith('#') || !ids.has(href.slice(1))) {
            use.remove();
        }
    }
}

async function readDataUrl(url, base, cache) {
    const key = new URL(url, base).href;
    if (!cache.has(key)) {
        cache.set(key, (async () => {
            try {
                const response = await fetch(key, { mode: 'cors', credentials: 'same-origin' });
                if (!response.ok) {
                    return null;
                }
                const blob = await response.blob();
                return await new Promise((resolve) => {
                    const reader = new FileReader();
                    reader.onload = () => resolve(reader.result);
                    reader.onerror = () => resolve(null);
                    reader.readAsDataURL(blob);
                });
            } catch {
                return null;
            }
        })());
    }
    return cache.get(key);
}

export async function embedImages(clone, cache) {
    const missing = new Map();
    for (const image of [...clone.querySelectorAll('image')]) {
        const href = image.getAttribute('href') ?? image.getAttribute('xlink:href') ?? '';
        if (!href || href.startsWith('data:')) {
            continue;
        }
        const data = await readDataUrl(href, document.baseURI, cache);
        if (data && !data.startsWith('data:text/html')) {
            image.removeAttribute('xlink:href');
            image.setAttribute('href', data);
            continue;
        }
        const id = image.closest('[data-id]')?.getAttribute('data-id') ?? image.closest('[data-for]')?.getAttribute('data-for');
        let ids = missing.get(href);
        if (!ids) {
            ids = new Set();
            missing.set(href, ids);
        }
        if (id) {
            ids.add(id);
        }
        image.remove();
    }
    return [...missing].map(([url, ids]) => ({ url, ids: [...ids] }));
}

function inlineStyles(root, read) {
    const families = new Set();
    const entries = [];
    const walk = (element, parent) => {
        const style = getComputedStyle(element);
        const definition = element.closest(EXPORT_DEFINITIONS);
        if ((style.display === 'none') && !definition) {
            entries.push({ element, remove: true });
            return;
        }
        const html = element.namespaceURI !== SVG_NS;
        const values = html ? null : exportValues(style, read);
        const attributes = [];
        if (html) {
            attributes.push(['style', EXPORT_HTML_PROPERTIES.map((name) => `${name}:${style.getPropertyValue(name)}`).join(';')]);
        } else {
            for (const [name, inherited, initial] of EXPORT_PROPERTIES) {
                const value = values.get(name);
                const base = inherited ? (parent?.get(name) ?? initial) : initial;
                if ((value !== base) || element.hasAttribute(name)) {
                    attributes.push([name, value]);
                }
            }
        }
        if (html || (element.localName === 'text')) {
            for (const family of style.fontFamily.split(',')) {
                families.add(normalizeFamily(family));
            }
        }
        entries.push({ element, attributes });
        for (const child of element.children) {
            walk(child, html ? parent : values);
        }
    };
    walk(root, null);
    for (const entry of entries) {
        const element = entry.element;
        if (entry.remove) {
            element.remove();
            continue;
        }
        for (const attribute of [...element.attributes]) {
            const name = attribute.name;
            if ((name === 'class') || (name === 'style') || (name.startsWith('data-') && !EXPORT_KEPT_ATTRIBUTES.has(name))) {
                element.removeAttribute(name);
            }
        }
        for (const [name, value] of entry.attributes) {
            element.setAttribute(name, value);
        }
    }
    return families;
}

async function fontFaceRules() {
    const result = [];
    const visit = (rules, base) => {
        for (const rule of rules) {
            if (rule instanceof CSSFontFaceRule) {
                result.push({ rule, base });
            } else if (rule instanceof CSSImportRule) {
                try {
                    if (rule.styleSheet) {
                        visit(rule.styleSheet.cssRules, rule.styleSheet.href ?? base);
                    }
                } catch {
                }
            } else if (rule.cssRules) {
                visit(rule.cssRules, base);
            }
        }
    };
    for (const sheet of document.styleSheets) {
        const base = sheet.href ?? document.baseURI;
        let rules = null;
        try {
            rules = sheet.cssRules;
        } catch {
            rules = null;
        }
        if (rules) {
            visit(rules, base);
            continue;
        }
        if (!sheet.href) {
            continue;
        }
        try {
            const response = await fetch(sheet.href, { mode: 'cors' });
            if (response.ok) {
                const parsed = new CSSStyleSheet();
                parsed.replaceSync((await response.text()).replace(/@import[^;]*;/g, ''));
                visit(parsed.cssRules, sheet.href);
            }
        } catch {
        }
    }
    return result;
}

async function embedFonts(families, cache) {
    if (families.size === 0) {
        return '';
    }
    const ranges = (value) => (value || 'U+0-10FFFF').replace(/\s+/g, '').toLowerCase();
    const loaded = new Set();
    for (const face of document.fonts ?? []) {
        if (face.status === 'loaded') {
            loaded.add(`${normalizeFamily(face.family)}|${ranges(face.unicodeRange)}`);
        }
    }
    const faces = [];
    for (const { rule, base } of await fontFaceRules()) {
        const family = rule.style.getPropertyValue('font-family');
        const range = rule.style.getPropertyValue('unicode-range');
        if (!families.has(normalizeFamily(family)) || !loaded.has(`${normalizeFamily(family)}|${ranges(range)}`)) {
            continue;
        }
        const sources = [...rule.style.getPropertyValue('src').matchAll(/url\(\s*(['"]?)(.*?)\1\s*\)\s*(?:format\(\s*(['"]?)(.*?)\3\s*\))?/g)]
            .map((match) => ({ url: match[2], format: match[4] ?? '' }));
        const source = sources.find((x) => x.format === 'woff2') ?? sources[0];
        const data = source ? await readDataUrl(source.url, base, cache) : null;
        if (!data) {
            continue;
        }
        const descriptors = ['font-weight', 'font-style', 'font-stretch', 'unicode-range']
            .map((name) => [name, rule.style.getPropertyValue(name)])
            .filter(([, value]) => value)
            .map(([name, value]) => `${name}:${value};`)
            .join('');
        faces.push(`@font-face{font-family:${family};src:url(${data})${source.format ? ` format("${source.format}")` : ''};${descriptors}}`);
    }
    return faces.join('');
}

export function canDrawAt(context, x, y) {
    try {
        context.fillStyle = '#010203';
        context.fillRect(x, y, 1, 1);
        const probe = context.getImageData(x, y, 1, 1).data;
        context.clearRect(x, y, 1, 1);
        return (probe[0] === 1) && (probe[1] === 2) && (probe[2] === 3);
    } catch {
        return false;
    }
}

async function rasterize(text, width, height, options) {
    const scale = options.scale > 0 ? options.scale : 1;
    const canvas = document.createElement('canvas');
    canvas.width = Math.max(1, Math.round(width * scale));
    canvas.height = Math.max(1, Math.round(height * scale));
    const context = canvas.getContext('2d');
    if (!context || (canvas.width !== Math.max(1, Math.round(width * scale))) || (canvas.height !== Math.max(1, Math.round(height * scale)))) {
        return { tooLarge: true };
    }
    if (!canDrawAt(context, canvas.width - 1, canvas.height - 1)) {
        return { tooLarge: true };
    }
    const url = URL.createObjectURL(new Blob([text], { type: 'image/svg+xml' }));
    try {
        const image = new Image();
        image.src = url;
        await image.decode();
        context.drawImage(image, 0, 0, canvas.width, canvas.height);
    } finally {
        URL.revokeObjectURL(url);
    }
    const blob = await new Promise((resolve) => canvas.toBlob(resolve, `image/${options.format}`, options.quality));
    return blob ? { blob } : { tooLarge: true };
}

function returnGhost(ghost, item, from) {
    const rect = item?.isConnected ? item.getBoundingClientRect() : null;
    if (!from || !rect || (rect.width === 0) || (rect.height === 0) || matchMedia('(prefers-reduced-motion: reduce)').matches) {
        ghost.remove();
        return;
    }
    ghost.hidden = false;
    const x = rect.left + (rect.width / 2) - from.x;
    const y = rect.top + (rect.height / 2) - from.y;
    const animation = ghost.animate([{ translate: '0 0' }, { translate: `${x}px ${y}px` }], { duration: RETURN_DURATION, easing: 'ease-out' });
    const remove = () => ghost.remove();
    animation.onfinish = remove;
    animation.oncancel = remove;
}

function ghostOf(item) {
    const ghost = document.createElement('div');
    ghost.className = 'mussel-diagram-drag-ghost';
    ghost.popover = 'manual';
    ghost.style.color = getComputedStyle(item).color;
    const source = item.querySelector('svg');
    const icon = source?.cloneNode(true);
    if (icon) {
        copyStyles(source, icon, '.mussel-diagram-palette-shape', ['fill', 'stroke']);
        copyStyles(source, icon, '.mussel-diagram-icon-light, .mussel-diagram-icon-dark', ['display']);
        ghost.append(icon);
    }
    document.body.append(ghost);
    ghost.showPopover?.();
    return ghost;
}

export function editedText(text, maxLines) {
    const value = text.replace(/\r\n?/g, '\n');
    return maxLines === 1 ? value.replace(/\s*\n\s*/g, ' ') : value;
}

function copyStyles(from, to, selector, names) {
    const copies = to.querySelectorAll(selector);
    for (const [i, element] of [...from.querySelectorAll(selector)].entries()) {
        const style = getComputedStyle(element);
        for (const name of names) {
            copies[i].style[name] = style[name];
        }
    }
}

function viewAt(x, y) {
    const root = document.elementFromPoint(x, y)?.closest('.mussel-diagram');
    return root ? (controllers.get(root) ?? null) : null;
}

export class DiagramController {
    constructor(root, dotnet, options, table, schema) {
        this.root = root;
        this.dotnet = dotnet;
        this.options = options;
        this.table = new DiagramTable(table);
        this.setSchema(schema);
        this.stage = root.querySelector('.mussel-diagram-stage');
        this.canvas = root.querySelector('.mussel-diagram-canvas');
        this.applyOptionClasses();
        this.viewports = [...root.querySelectorAll('.mussel-diagram-viewport')];
        this.overlay = root.querySelector('.mussel-diagram-overlay > .mussel-diagram-viewport');
        this.gridLayer = root.querySelector('.mussel-diagram-grid');
        this.pagesLayer = root.querySelector('.mussel-diagram-pages');
        this.measurePages();
        this.uid = Math.random().toString(36).slice(2, 10);
        this.layers = {};
        for (const name of ['candidates', 'guides', 'selection', 'pending', 'preview', 'handles', 'arrows']) {
            const layer = svg('g', { class: `mussel-diagram-layer-${name}` });
            this.overlay?.append(layer);
            this.layers[name] = layer;
        }
        this.cover = document.createElement('div');
        this.cover.className = 'mussel-diagram-cursor';
        root.append(this.cover);
        this.view = { x: 0, y: 0, zoom: Math.min(options.maxZoom, Math.max(options.minZoom, 1)) };
        this.gesture = null;
        this.glide = null;
        this.scrollBars = null;
        this.pan = null;
        this.press = null;
        this.drag = null;
        this.linking = null;
        this.placing = null;
        this.placed = false;
        this.placedBefore = false;
        this.toolNumber = options.toolNumber ?? 0;
        this.nudge = null;
        this.hover = null;
        this.picker = null;
        this.marks = [];
        this.selection = new Set();
        this.marked = new Map();
        this.drawnObserver = new MutationObserver(() => {
            this.markSelection();
            this.refreshRouteHandles();
        });
        this.watchingDrawn = false;
        this.commits = Promise.resolve();
        this.pending = [];
        this.grasp = NO_GRASP;
        this.rejections = 0;
        this.sentSelection = null;
        this.selectionSends = 0;
        this.selectionNumber = 0;
        this.answerLimit = ANSWER_LIMIT;
        this.waiting = false;
        this.reason = null;
        this.spaceDown = false;
        this.settleTimer = 0;
        this.frameRequest = 0;
        this.drawnZoom = null;
        this.gridKey = '';
        this.size = { width: root.clientWidth, height: root.clientHeight };
        this.fitWhenShown(() => {
            this.view = { ...this.view, x: 0, y: 0 };
            this.applyView();
            this.notifyViewport();
        });
        this.labels = new LabelWriter(this.canvas);
        this.labels.tooltips = options.tooltipEnabled !== false;
        this.badgeLayer = root.querySelector('.mussel-diagram-badges');
        this.badges = this.badgeLayer ? new BadgeWriter(this.badgeLayer, () => this.refreshHandles()) : null;
        this.labels.onLinkLabel = (id) => this.badges?.writeFor(id);
        this.labels.onFit = (elements) => this.checkFits(elements);
        this.commandMap = new Map();
        this.commandNames = new Map();
        this.editor = null;
        this.external = null;
        this.externalFrame = 0;
        this.received = new Map();
        this.receivedNumber = 0;
        this.pasted = null;
        this.copyWrite = null;
        this.copies = 0;
        this.paletteTypes = null;
        this.recentTypes = [];
        this.selectWhenAdded = null;
        this.lastPointer = null;
        this.mac = /Mac|iPhone|iPad/.test(navigator.platform ?? '');
        this.inFlight = new Set();
        this.fitsInFlight = new Set();
        this.exports = new Map();
        this.touches = new Map();
        this.pinch = null;
        this.commandsInFlight = new Set();
        this.selectionsInFlight = new Set();
        this.commandChain = Promise.resolve();
        this.selectionMark = 0;
        this.bar = null;
        this.barBounds = undefined;
        this.keyMenu = null;
        this.listeners = [];
        this.pointerInput = false;
        this.penOrTouch = false;
        this.typed = null;
        this.held = null;
        this.compositionEnded = 0;
        this.sinkPlaced = false;
        this.sink = this.createSink();
        root.prepend(this.sink);
        this.listen(window, 'pointerdown', (e) => {
            this.pointerInput = true;
            this.penOrTouch = (e.pointerType === 'pen') || (e.pointerType === 'touch');
            this.flushNudge();
        }, true);
        this.listen(window, 'keydown', () => {
            this.pointerInput = false;
            this.showRing();
        }, true);
        this.listen(window, 'keydown', (e) => {
            if ((e.key === 'Escape') && (this.placing || this.options.picking) && !e.defaultPrevented && !root.contains(e.target)) {
                this.cancelTool();
            }
        });
        this.listen(window, 'keydown', (e) => this.updatePlacement(e), true);
        this.listen(window, 'keyup', (e) => this.updatePlacement(e), true);
        this.listen(window, 'scroll', () => this.followScroll(), { capture: true, passive: true });
        this.listen(root, 'wheel', (e) => this.onWheel(e), { passive: false });
        this.listen(root, 'pointerdown', (e) => this.onPointerDown(e));
        this.listen(root, 'pointermove', (e) => this.onPointerMove(e));
        this.listen(root, 'pointerup', (e) => this.onPointerUp(e));
        this.listen(root, 'pointercancel', (e) => this.onPointerCancel(e));
        this.listen(root, 'lostpointercapture', (e) => {
            if (!this.cover.hasPointerCapture(e.pointerId)) {
                this.onPointerCancel(e);
            }
        });
        this.listen(root, 'pointerleave', (e) => {
            if (e.pointerType !== 'touch') {
                this.lastPointer = null;
                this.clearHover();
                this.aimLinking(e);
                this.aimPlacing(e, false);
            }
        });
        this.listen(root, 'keydown', (e) => this.onKeyDown(e));
        this.listen(root, 'keyup', (e) => this.onKeyUp(e));
        this.listen(root, 'mousedown', (e) => {
            if (!e.target?.closest?.(INPUT_SELECTOR) && !this.bar?.element.contains(e.target) && !this.picker?.element.contains(e.target)) {
                e.preventDefault();
            }
        });
        this.listen(root, 'focusout', (e) => {
            if (!root.contains(e.relatedTarget)) {
                this.setSpace(false);
                this.flushNudge();
            }
        });
        this.listen(root, 'dblclick', (e) => this.onDoubleClick(e));
        this.listen(root, 'contextmenu', (e) => this.onContextMenu(e));
        this.listen(document, 'paste', (e) => this.onPaste(e));
        this.listen(window, 'dragenter', (e) => this.onDragOver(e));
        this.listen(window, 'dragover', (e) => this.onDragOver(e));
        this.listen(window, 'dragleave', (e) => {
            if (!root.contains(e.relatedTarget)) {
                this.setReceiving(false);
            }
        });
        this.listen(window, 'drop', (e) => this.onDrop(e));
        this.versionObserver = new MutationObserver(() => {
            this.settlePending();
            if (this.nudge?.live) {
                this.placeMoved(this.nudge);
            }
            if (this.drag) {
                this.requestFrame();
            }
            this.barBounds = undefined;
            this.markSelection();
            this.refreshRouteHandles();
            this.placeSelectionBar();
        });
        this.versionObserver.observe(root, { attributes: true, attributeFilter: ['data-version'] });
        this.resizeObserver = new ResizeObserver(() => this.onResize());
        this.resizeObserver.observe(root);
        this.connectBar();
        this.syncScrollBars();
        this.applyView();
        this.applyTool();
        this.notifyViewport();
        controllers.set(root, this);
        this.labels.flushFits();
    }

    ready() {
        this.root.dataset.attached = '';
    }

    createSink() {
        const sink = document.createElement('textarea');
        sink.className = 'mussel-diagram-sink mussel-diagram-nowheel';
        sink.rows = 1;
        sink.spellcheck = false;
        sink.readOnly = true;
        sink.setAttribute('autocomplete', 'off');
        sink.setAttribute('autocorrect', 'off');
        sink.setAttribute('autocapitalize', 'off');
        sink.addEventListener('keydown', (e) => {
            if (this.editor) {
                this.onEditorKey(e);
            }
        });
        sink.addEventListener('input', (e) => this.onSinkInput(e));
        sink.addEventListener('compositionend', (e) => {
            this.compositionEnded = performance.now();
            const held = this.held;
            this.held = null;
            if (!this.editor) {
                sink.value = '';
                if (held) {
                    if (e.data) {
                        this.queueTyped(held.id, held.slot, e.data);
                    }
                    this.syncSink();
                    this.flushTyped();
                }
            }
        });
        sink.addEventListener('focus', () => {
            this.syncSink();
            this.showRing();
        });
        sink.addEventListener('blur', () => {
            if (this.editor) {
                this.finishEdit(true);
            }
            this.showRing();
        });
        return sink;
    }

    listen(target, type, handler, options) {
        target.addEventListener(type, handler, options);
        this.listeners.push(() => target.removeEventListener(type, handler, options));
    }

    setOptions(options) {
        const tooltips = options.tooltipEnabled !== false;
        if (this.labels.tooltips !== tooltips) {
            this.labels.tooltips = tooltips;
            this.labels.writeAll(true);
        }
        const bounds = this.options.panBounds;
        const picks = options.picking && !this.options.picking;
        this.options = currentTool(options, this.options, this.toolNumber);
        if (picks) {
            this.finishEdit(true);
            this.closePicker();
            this.loseExternal();
        }
        this.connectBar();
        this.syncSink();
        this.applyDetail();
        const zoom = this.view.zoom * (this.gesture?.k ?? 1);
        if ((zoom < options.minZoom) || (zoom > options.maxZoom)) {
            this.foldGesture();
            const center = this.toWorld(this.centerPoint());
            this.setView(this.view.zoom, center.x, center.y);
        } else if (!sameBounds(bounds, options.panBounds)) {
            const view = this.view;
            this.foldGesture();
            this.applyView();
            if (this.view !== view) {
                this.notifyViewport();
            }
        }
        if (this.panTool()) {
            this.clearHover();
        }
        if (!this.connectTool()) {
            this.endLinking();
        }
        this.applyTool();
        this.refreshDrag();
        this.applyOptionClasses();
        this.syncScrollBars();
        this.gridKey = '';
        this.updateGrid();
        this.updatePages();
        this.drawSelection();
    }

    syncScrollBars() {
        const visible = Boolean(this.options.scrollBarsVisible);
        if (Boolean(this.scrollBars) !== visible) {
            this.scrollBars?.dispose();
            this.scrollBars = visible ? new ScrollBars(this) : null;
        }
        this.scrollBars?.refresh();
    }

    applyOptionClasses() {
        const options = this.options;
        this.canvas?.style.setProperty('--mussel-diagram-link-hit-width', String(options.linkHitWidth ?? 10));
        this.canvas?.classList.toggle('mussel-diagram-no-move', !options.moveEnabled || this.panTool());
        this.canvas?.classList.toggle('mussel-diagram-no-connect', !options.connectEnabled || this.panTool());
        this.canvas?.classList.toggle('mussel-diagram-pan-drag', (options.backgroundDrag === 'pan') && options.panEnabled);
        this.canvas?.classList.toggle('mussel-diagram-pan-tool', this.panTool() && options.panEnabled);
        this.canvas?.classList.toggle('mussel-diagram-connect-tool', this.connectTool() && options.connectEnabled);
    }

    panTool() {
        return (this.options.tool === 'pan') || Boolean(this.options.picking);
    }

    connectTool() {
        return this.options.tool === 'connect';
    }

    placeType() {
        const { tool, placingType, placingItem, dropEnabled, picking } = this.options;
        if ((tool !== 'place') || !dropEnabled || picking) {
            return null;
        }
        if (placingItem) {
            return itemType(placingItem);
        }
        const type = this.schema.types.get(placingType);
        return type && !type.overlay ? type : null;
    }

    applyTool() {
        const type = this.placeType();
        const placed = this.placing?.type ?? null;
        if (samePlacement(type, placed)) {
            return;
        }
        if (type?.item && (type.item.id === placed?.item?.id)) {
            this.placing.type = type;
            this.requestFrame();
        } else {
            this.endPlacing();
            if (type) {
                this.startPlacing(type);
            }
        }
    }

    setTool(tool, placingType = this.options.placingType, placingItem = this.options.placingItem ?? null) {
        this.toolNumber++;
        this.options = { ...this.options, tool, placingType, placingItem };
        this.applyTool();
        if (this.dotnet) {
            this.track(this.answered(this.dotnet.invokeMethodAsync('OnToolChangedAsync', tool === 'place', placingType, placingItem?.id ?? null, this.toolNumber)).catch(() => { }));
        }
    }

    pickPlacing(typeName, item = null) {
        const type = item ? itemType(item) : this.schema.types.get(typeName);
        if (this.placing && samePlacement(this.placing.type, type)) {
            this.setTool('select');
        } else if (type && this.options.dropEnabled) {
            this.setTool('place', typeName, item);
        }
        this.focusRoot();
    }

    startPlacing(type) {
        this.finishEdit(true);
        this.closePicker();
        this.endLinking();
        this.clearHover();
        this.placing = this.newPlacement({ touch: false }, type, null);
        this.watchDrawn(this.placing);
        this.root.classList.add('mussel-diagram-placing');
        this.placeSelectionBar();
    }

    aimPlacing(event, inside = true) {
        const placing = this.placing;
        if (!placing || this.external) {
            return;
        }
        placing.client = { x: event.clientX, y: event.clientY };
        placing.alt = event.altKey;
        placing.inside = inside;
        this.requestFrame();
    }

    renderPlacing() {
        const placing = this.placing;
        if (!placing || this.external) {
            return;
        }
        if (placing.inside && !this.waiting) {
            const { left, top } = this.root.getBoundingClientRect();
            placing.point = { x: placing.client.x - left, y: placing.client.y - top };
            this.updateExternal(placing);
        } else if (placing.bounds) {
            this.clearExternalMarks(placing);
        }
    }

    place(event, press) {
        const placing = this.placing;
        if (!placing || this.waiting || this.external) {
            return;
        }
        const point = this.point(event);
        if ((point.x < 0) || (point.y < 0) || (point.x > this.size.width) || (point.y > this.size.height)) {
            return;
        }
        placing.client = { x: event.clientX, y: event.clientY };
        placing.alt = event.altKey;
        placing.point = point;
        placing.lines = null;
        this.updateExternal(placing);
        this.commitPlacing(placing, press);
    }

    commitPlacing(placing, press) {
        placing.inside = true;
        placing.startVersion = this.table.version;
        const drop = { ...placing };
        this.clearExternalMarks(placing);
        placing.inside = !press.touch;
        if (this.commitExternal(drop)) {
            this.placed = true;
            if (!keepsTool(this.options.toolLocked, press.keys, this.mac)) {
                this.setTool('select');
            }
        }
    }

    startPlacingSize(press) {
        const placing = this.placing;
        const type = placing?.type;
        if (!type?.resizable || !this.options.resizeEnabled || (type.attachable && this.frameNear(press.world, type.name, null))) {
            return false;
        }
        placing.lines = this.snapLines(new Set());
        const snap = (axis) => this.snapAxisOrGrid(placing.lines[axis], [press.world[axis]], press.world[axis], false);
        this.beginDrag({ kind: 'place', placing, press, startWorld: press.world, from: { x: snap('x'), y: snap('y') } });
        return true;
    }

    updatePlacingSize(drag) {
        const { placing, startWorld, world } = drag;
        const { type } = placing;
        placing.lines ??= this.snapLines(new Set());
        const snap = (axis, value) => this.snapAxisOrGrid(placing.lines[axis], [value], value, drag.alt);
        const free = { delta: 0, line: null };
        const from = drag.alt ? { x: free, y: free } : drag.from;
        const [toX, toY] = [snap('x', world.x), snap('y', world.y)];
        const start = { x: startWorld.x + from.x.delta, y: startWorld.y + from.y.delta, w: 0, h: 0 };
        const handle = `${world.y < startWorld.y ? 'n' : 's'}${world.x < startWorld.x ? 'w' : 'e'}`;
        const edges = resizeEdges(start, handle, world.x + toX.delta - start.x, world.y + toY.delta - start.y);
        placing.point = drag.point;
        placing.alt = drag.alt;
        placing.attach = null;
        placing.snappedX = (from.x.line !== null) || (toX.line !== null);
        placing.snappedY = (from.y.line !== null) || (toY.line !== null);
        placing.bounds = limitResize(edges, handle, { ...sizeLimits(type), inner: null });
        this.showPlacement(placing, startWorld, false);
    }

    endPlacing() {
        const placing = this.placing;
        if (!placing) {
            return;
        }
        this.placing = null;
        if (this.drag?.placing === placing) {
            this.cancelDrag(true);
        }
        placing.watcher.disconnect();
        this.clearExternalMarks(placing);
        this.root.classList.remove('mussel-diagram-placing');
        this.placeSelectionBar();
    }

    applyDetail() {
        this.stage?.classList.toggle('mussel-diagram-low-detail', this.view.zoom < this.options.detailZoom);
    }

    setNotAllowed(on) {
        this.root.classList.toggle('mussel-diagram-not-allowed', on);
    }

    setSchema(schema) {
        const first = (list) => {
            const map = new Map();
            for (const item of list) {
                if (!map.has(item.name)) {
                    map.set(item.name, item);
                }
            }
            return map;
        };
        this.schema = {
            list: schema.types,
            types: first(schema.types),
            linkTypes: first(schema.linkTypes),
            portKinds: first(schema.portKinds ?? []),
            order: new Map((schema.order ?? []).map((name, i) => [name, i])),
            defaultLinkType: schema.defaultLinkType ?? schema.linkTypes[0]?.name ?? null,
            reasons: schema.reasons ?? {},
            texts: schema.texts ?? { searchPlaceholder: '', noMatches: '' },
        };
        this.wantedIcons = new Set();
        this.findEdges();
        if (this.sink) {
            this.applyTool();
        }
        this.refreshDrag();
        this.refreshOverviews();
        this.labels?.checkAll();
    }

    findEdges() {
        for (const box of this.table.boxes.values()) {
            if (box.outline === 'path') {
                box.edges = this.schema.types.get(box.type)?.edges;
            }
        }
    }

    wantIcons(ids) {
        const fresh = ids.filter((id) => id && !this.wantedIcons.has(id));
        if ((fresh.length === 0) || !this.dotnet) {
            return;
        }
        for (const id of fresh) {
            this.wantedIcons.add(id);
        }
        this.dotnet.invokeMethodAsync('WantIcons', fresh).catch(() => { });
    }

    checkFits(elements) {
        if (!this.dotnet) {
            return;
        }
        const sizes = [];
        for (const element of elements) {
            const slot = element.getAttribute('data-slot');
            const id = (slot === null ? element : element.parentElement)?.getAttribute('data-id');
            const saved = element.getAttribute(slot === null ? 'data-fit' : 'data-size');
            if (!element.isConnected || !id || (saved === null) || this.pending.some((entry) => entry.fitId === id)) {
                continue;
            }
            const size = slot === null ? this.fitSize(element, null) : ceilSize(element.musselWidth, element.musselLines * LINE_HEIGHT * element.musselFontSize);
            if ((size.width > 0) && !sameSize(size, saved, slot === null ? 0 : 1)) {
                sizes.push({ id, slot, ...size });
            }
        }
        for (const { ids, slots, widths, heights } of fitMessages(sizes)) {
            this.track(this.track(this.answered(this.dotnet.invokeMethodAsync('FitAsync', ids, slots, widths, heights)).catch(() => { })), this.fitsInFlight);
        }
    }

    async whenFitted() {
        this.labels.flush();
        while (this.fitsInFlight.size > 0) {
            await Promise.allSettled([...this.fitsInFlight]);
            this.labels.flush();
        }
    }

    fitSize(group, override) {
        const type = this.schema.types.get(group.getAttribute('data-type'));
        const labels = [];
        for (const label of group.querySelectorAll(':scope > .mussel-diagram-label:not([data-size])')) {
            const { width, height } = this.labels.measure(label, override?.label === label ? override.text : (label.getAttribute('data-label') ?? ''));
            labels.push({ row: label.getAttribute('data-valign') ?? 'middle', column: label.getAttribute('text-anchor') ?? 'middle', width, height });
        }
        return contentSize(labels, LABEL_PADDING, type?.minW ?? 0, type?.minH ?? 0);
    }

    setTable(table, replaced) {
        if ((this.table.root?.id ?? null) !== (table.root?.id ?? null)) {
            this.cancelDrag(true);
            this.endLinking();
            this.closePicker();
        }
        if (replaced) {
            this.cancelDrag(true);
            this.endLinking();
            this.cancelNudge();
            this.loseExternal();
            this.closePicker();
            if (this.editor) {
                this.closeEditor();
                this.focusRoot();
            }
        }
        if (replaced && (this.pending.length > 0)) {
            this.revertFrom(this.pending[0]);
        }
        this.table.set(table);
        this.findEdges();
        this.pruneSelection();
        this.afterTableChange();
    }

    applyChanges(changes) {
        this.table.apply(changes);
        this.findEdges();
        this.pruneSelection();
        this.afterTableChange();
    }

    afterTableChange() {
        this.measurePages();
        this.updatePages();
        if (this.editor && !this.table.boxes.has(this.editor.id) && !this.table.links.has(this.editor.id)) {
            this.closeEditor();
        }
        this.placeEditor();
        this.syncSink();
        const drag = this.drag;
        if (drag && this.dragLost(drag)) {
            if ((drag.kind === 'connect') || (drag.kind === 'reconnect')) {
                this.cancelDrag(true);
            } else {
                this.rebaseDrag(drag);
            }
        }
        this.refreshDrag();
        const nudge = this.nudge;
        if (nudge) {
            if (this.dragLost(nudge)) {
                this.cancelNudge();
            } else if (this.dragSetsChanged(nudge)) {
                this.flushNudge();
            } else {
                this.rebaseNudge();
            }
        }
        if (this.awaitedSelection?.size) {
            let added = false;
            for (const id of [...this.awaitedSelection]) {
                if (this.table.boxes.has(id) || this.table.links.has(id)) {
                    this.awaitedSelection.delete(id);
                    this.selection.add(id);
                    added = true;
                }
            }
            if (added) {
                this.drawSelection();
            }
        }
        const placed = this.selectWhenAdded;
        if (placed && (this.table.boxes.has(placed.id) || this.table.links.has(placed.id))) {
            this.selectWhenAdded = null;
            this.selectNew(placed.id, placed.sends);
        }
        this.refreshOverviews();
    }

    reasonText(kind) {
        return this.schema.reasons[kind] ?? kind;
    }

    point(event) {
        const rect = this.root.getBoundingClientRect();
        return { x: event.clientX - rect.left, y: event.clientY - rect.top };
    }

    toWorld(point) {
        return { x: (point.x - this.view.x) / this.view.zoom, y: (point.y - this.view.y) / this.view.zoom };
    }

    visibleArea(view = this.view) {
        const { x, y, zoom } = view;
        return { x: -x / zoom, y: -y / zoom, w: this.size.width / zoom, h: this.size.height / zoom };
    }

    coveredArea() {
        const area = this.visibleArea();
        if (!this.glide) {
            return area;
        }
        const from = this.visibleArea(this.glide.from);
        const x = Math.min(area.x, from.x);
        const y = Math.min(area.y, from.y);
        return { x, y, w: Math.max(area.x + area.w, from.x + from.w) - x, h: Math.max(area.y + area.h, from.y + from.h) - y };
    }

    shownArea() {
        return this.visibleArea(composeView(this.view, this.gesture));
    }

    strokeZoom() {
        return Math.max(this.view.zoom, this.glide?.from.zoom ?? 0);
    }

    refreshOverviews() {
        this.scrollBars?.refresh();
        for (const minimap of minimaps.get(this.root) ?? []) {
            minimap.requestFrame();
        }
    }

    element(id) {
        return this.canvas.querySelector(`[data-id="${CSS.escape(id)}"]`);
    }

    applyView() {
        this.view = limitView(this.view, this.size.width, this.size.height, this.options.panBounds);
        const { x, y, zoom } = this.view;
        const transform = `translate(${x},${y}) scale(${zoom})`;
        for (const viewport of this.viewports) {
            viewport.setAttribute('transform', transform);
        }
        this.applyDetail();
        this.updateGrid();
        this.updatePages();
        if (this.drawnZoom !== zoom) {
            this.drawSelection();
        }
        this.placeEditor();
        this.placeSelectionBar();
        this.refreshOverviews();
        if (this.drag || this.linking) {
            this.requestFrame();
        }
        this.refreshPlacing();
    }

    updateGrid() {
        if (!this.gridLayer) {
            return;
        }
        if (!this.options.gridVisible || !(this.options.gridSize > 0)) {
            if (this.gridKey !== 'off') {
                this.gridLayer.replaceChildren();
                this.gridKey = 'off';
            }
            return;
        }
        const zoom = this.view.zoom;
        let spacing = this.options.gridSize;
        while (spacing * zoom < GRID_MINIMUM) {
            spacing *= 2;
        }
        const { gridStyle, gridMajorInterval, gridMajorLineWidth } = this.options;
        const strokeZoom = this.strokeZoom();
        const key = `${gridStyle}:${spacing}:${strokeZoom}:${gridMajorInterval}:${gridMajorLineWidth}`;
        if (key !== this.gridKey) {
            this.gridKey = key;
            const id = `mussel-diagram-${this.uid}-grid`;
            const tile = gridTile(gridStyle, spacing, strokeZoom, gridMajorInterval, gridMajorLineWidth);
            const pattern = svg('pattern', { id, x: tile.offset, y: tile.offset, width: tile.size, height: tile.size, patternUnits: 'userSpaceOnUse' });
            for (const { tag, ...attributes } of tile.shapes) {
                pattern.append(svg(tag, attributes));
            }
            this.gridRect = svg('rect', { class: 'mussel-diagram-grid-fill', fill: `url(#${id})` });
            this.gridLayer.replaceChildren(pattern, this.gridRect);
        }
        const area = this.coveredArea();
        this.gridRect.setAttribute('x', String(area.x));
        this.gridRect.setAttribute('y', String(area.y));
        this.gridRect.setAttribute('width', String(area.w));
        this.gridRect.setAttribute('height', String(area.h));
    }

    measurePages() {
        let left = Infinity;
        let top = Infinity;
        let right = -Infinity;
        let bottom = -Infinity;
        for (const box of this.table.boxes.values()) {
            left = Math.min(left, box.x);
            top = Math.min(top, box.y);
            right = Math.max(right, box.x + box.w);
            bottom = Math.max(bottom, box.y + box.h);
        }
        this.pageExtent = { left, top, right, bottom };
    }

    updatePages() {
        const layer = this.pagesLayer;
        if (!layer) {
            return;
        }
        const page = this.options.pageSize;
        if (!page) {
            layer.replaceChildren();
            return;
        }
        let path = layer.firstElementChild;
        if (!path) {
            path = svg('path', {});
            layer.append(path);
        }
        const period = dashPeriod(getComputedStyle(path).strokeDasharray);
        path.setAttribute('d', pagePath(this.pageExtent, page, this.coveredArea(), this.view.zoom, period));
    }

    tellGrasp(released) {
        const holders = [...this.pending, this.nudge, this.editor, this.drag, released];
        const moved = holders.flatMap((holder) => holder?.moved ?? []);
        const held = holders.flatMap((holder) => holder?.held ?? []);
        const grasp = JSON.stringify([moved, held]);
        if (grasp !== this.grasp) {
            this.grasp = grasp;
            this.dotnet?.invokeMethodAsync('OnGraspChanged', moved, held).catch(() => { });
        }
    }

    releaseGrasp() {
        if (this.grasp !== NO_GRASP) {
            this.tellGrasp();
        }
    }

    notifyViewport(released) {
        this.tellGrasp(released);
        const { x, y, zoom } = this.view;
        this.dotnet?.invokeMethodAsync('OnViewportChanged', zoom, x, y, this.size.width, this.size.height).catch(() => { });
    }

    leaveView() {
        const glide = this.glide;
        if (!glide) {
            this.foldGesture();
            return { view: this.view, running: false };
        }
        const view = composeView(this.view, this.gesture);
        this.clearGlide();
        return { view, running: glide.running };
    }

    clearGlide() {
        cancelAnimationFrame(this.glide.frame);
        clearTimeout(this.glide.timer);
        this.glide = null;
        this.gesture = null;
        this.stage.style.transform = '';
    }

    enterView(left) {
        if (!left || !this.canGlide(left.view)) {
            this.applyView();
            this.notifyViewport();
            return;
        }
        clearTimeout(this.settleTimer);
        this.settleTimer = 0;
        this.view = limitView(this.view, this.size.width, this.size.height, this.options.panBounds);
        const glide = { from: left.view, start: null, running: false, frame: 0, timer: 0 };
        this.glide = glide;
        this.showGlide(0);
        this.applyView();
        const { x, y, zoom } = this.view;
        const { x: fromX, y: fromY, w, h } = this.visibleArea(left.view);
        const run = () => {
            clearTimeout(glide.timer);
            if ((this.glide === glide) && !glide.running) {
                glide.running = true;
                glide.frame = requestAnimationFrame((now) => this.stepGlide(glide, now));
            }
        };
        this.tellGrasp();
        const told = this.dotnet?.invokeMethodAsync('OnViewportGlided', zoom, x, y, this.size.width, this.size.height, fromX, fromY, w, h).catch(() => { }) ?? Promise.resolve();
        if (left.running) {
            glide.start = performance.now();
            run();
        } else {
            glide.timer = setTimeout(run, GLIDE_WAIT);
            told.then(run);
        }
    }

    canGlide(from) {
        const { x, y, zoom } = this.view;
        const still = (Math.abs(from.zoom - zoom) < 1e-6) && (Math.abs(from.x - x) < 0.5) && (Math.abs(from.y - y) < 0.5);
        return !still && (this.options.animationDuration > 0) && ('attached' in this.root.dataset) && (this.size.width > 0) && (this.size.height > 0) &&
            !this.drag && !this.press && !this.pan && !this.pinch && !this.editor && !this.external && !this.linking && !this.placing &&
            !document.hidden && !matchMedia('(prefers-reduced-motion: reduce)').matches;
    }

    showGlide(progress) {
        const shown = glideView(this.glide.from, this.view, progress);
        const k = shown.zoom / this.view.zoom;
        this.gesture = { k, x: shown.x - (this.view.x * k), y: shown.y - (this.view.y * k), point: this.centerPoint() };
        this.stage.style.transform = `matrix(${this.gesture.k},0,0,${this.gesture.k},${this.gesture.x},${this.gesture.y})`;
    }

    stepGlide(glide, now) {
        glide.start ??= now;
        const progress = Math.max(0, (now - glide.start) / this.options.animationDuration);
        if (!(progress < 1)) {
            this.endGlide();
            return;
        }
        this.showGlide(progress);
        this.placeSelectionBar();
        this.refreshOverviews();
        glide.frame = requestAnimationFrame((time) => this.stepGlide(glide, time));
    }

    endGlide() {
        this.clearGlide();
        this.applyView();
        this.dotnet?.invokeMethodAsync('OnGlideEnded').catch(() => { });
    }

    arrive() {
        if (this.glide) {
            this.endGlide();
        } else {
            this.foldGesture();
        }
    }

    setView(zoom, centerX, centerY) {
        this.unfitted = null;
        this.leaveView();
        const limited = Math.min(this.options.maxZoom, Math.max(this.options.minZoom, zoom));
        this.view = { zoom: limited, x: (this.size.width / 2) - (centerX * limited), y: (this.size.height / 2) - (centerY * limited) };
        this.enterView(null);
    }

    fit(bounds, margin, maxZoom = this.options.maxZoom) {
        this.fitTo(this.drawnBounds(bounds), margin, maxZoom);
        this.fitWhenShown(() => this.fit(bounds, margin, maxZoom));
    }

    fitWhenShown(fit) {
        this.unfitted = (this.size.width > 0) && (this.size.height > 0) ? null : fit;
    }

    fitTo(bounds, margin, maxZoom = this.options.maxZoom) {
        const left = this.leaveView();
        this.view = fitView(bounds, this.size.width, this.size.height, margin, this.options.minZoom, Math.min(maxZoom, this.options.maxZoom));
        this.enterView(left);
    }

    drawnBounds(bounds) {
        let left = bounds.x;
        let top = bounds.y;
        let right = bounds.x + bounds.width;
        let bottom = bounds.y + bounds.height;
        const layers = this.canvas?.querySelectorAll(':scope > .mussel-diagram-viewport > :is(.mussel-diagram-groups, .mussel-diagram-overlay-groups, .mussel-diagram-links, .mussel-diagram-nodes, .mussel-diagram-badges)') ?? [];
        for (const layer of layers) {
            const box = layer.getBBox();
            if ((box.width > 0) || (box.height > 0)) {
                left = Math.min(left, box.x);
                top = Math.min(top, box.y);
                right = Math.max(right, box.x + box.width);
                bottom = Math.max(bottom, box.y + box.height);
            }
        }
        return { x: left, y: top, width: right - left, height: bottom - top };
    }

    onWheel(event) {
        if (event.target.closest?.('.mussel-diagram-nowheel, .mussel-diagram-picker')) {
            return;
        }
        const action = wheelAction(event, this.options);
        if (!action || !this.takesWheel()) {
            return;
        }
        event.preventDefault();
        const delta = wheelDelta(event, this.size.height);
        if (action === 'zoom') {
            this.zoomBy(Math.exp(-delta.y * WHEEL_ZOOM_RATE), this.point(event));
            if (this.drag || this.press || this.pan || this.external || this.linking || this.placing) {
                this.foldGesture(false);
            }
        } else {
            this.foldGesture();
            const dx = event.shiftKey && (delta.x === 0) ? delta.y : delta.x;
            const dy = event.shiftKey && (delta.x === 0) ? 0 : delta.y;
            this.view = { ...this.view, x: this.view.x - dx, y: this.view.y - dy };
            this.applyView();
        }
        this.scheduleSettle();
    }

    takesWheel() {
        return !this.options.wheelRequiresFocus || Boolean(this.external) || this.root.contains(document.activeElement);
    }

    zoomBy(factor, point) {
        if (this.glide) {
            this.foldGesture(false);
        }
        const gesture = this.gesture ?? { k: 1, x: 0, y: 0 };
        const allowed = limitFactor(this.view.zoom * gesture.k, factor, this.options.minZoom, this.options.maxZoom);
        this.gesture = this.limitGesture({
            k: gesture.k * allowed,
            x: point.x - ((point.x - gesture.x) * allowed),
            y: point.y - ((point.y - gesture.y) * allowed),
            point,
        });
        this.stage.style.transform =`matrix(${this.gesture.k},0,0,${this.gesture.k},${this.gesture.x},${this.gesture.y})`;
        this.placeSelectionBar();
        this.refreshOverviews();
    }

    limitGesture(gesture) {
        const view = composeView(this.view, gesture);
        const limited = limitView(view, this.size.width, this.size.height, this.options.panBounds);
        return limited === view ? gesture : { ...gesture, x: limited.x - (this.view.x * gesture.k), y: limited.y - (this.view.y * gesture.k) };
    }

    foldGesture(round = true) {
        if (!this.gesture) {
            if (round && this.unrounded) {
                this.view = roundZoom(this.view, this.unrounded, this.options.minZoom, this.options.maxZoom);
                this.unrounded = null;
                this.applyView();
            }
            return;
        }
        const { point } = this.gesture;
        const view = composeView(this.view, this.gesture);
        if (this.glide) {
            this.clearGlide();
            this.scheduleSettle();
        }
        this.gesture = null;
        this.view = round ? roundZoom(view, point, this.options.minZoom, this.options.maxZoom) : view;
        this.unrounded = round ? null : point;
        this.stage.style.transform = '';
        this.applyView();
    }

    scheduleSettle() {
        clearTimeout(this.settleTimer);
        this.settleTimer = setTimeout(() => this.settle(), SETTLE_DELAY);
    }

    settle(released) {
        this.foldGesture();
        clearTimeout(this.settleTimer);
        this.settleTimer = 0;
        this.notifyViewport(released);
    }

    flushSettle(released) {
        if (this.settleTimer !== 0) {
            this.settle(released);
        }
    }

    hit(event) {
        if (!this.canvas.contains(event.target)) {
            return null;
        }
        const badge = event.target.closest('.mussel-diagram-badge');
        if (badge) {
            const id = badge.parentElement?.getAttribute('data-for');
            const box = this.table.boxes.has(id);
            if (!box && !this.table.links.has(id)) {
                return null;
            }
            return badge.hasAttribute('data-clickable') ? { kind: 'badge', id, index: Number(badge.getAttribute('data-index')) } : { kind: 'element', id, box };
        }
        const collapse = event.target.closest('.mussel-diagram-collapse');
        if (collapse) {
            const id = collapse.parentElement?.getAttribute('data-id');
            if (this.table.boxes.has(id)) {
                return { kind: 'collapse', id };
            }
        }
        const button = event.target.closest('.mussel-diagram-button:not([data-disabled])');
        if (button) {
            const id = button.parentElement?.getAttribute('data-id');
            if (this.table.boxes.has(id)) {
                return { kind: 'button', id, name: button.getAttribute('data-button') };
            }
        }
        const target = event.target.closest(ELEMENT_SELECTOR);
        if (!target || !this.canvas.contains(target)) {
            return null;
        }
        const id = target.getAttribute('data-id');
        if (this.table.boxes.has(id)) {
            return { kind: 'element', id, box: true };
        }
        if (!this.table.links.has(id)) {
            return null;
        }
        const label = event.target.closest('.mussel-diagram-link-label');
        return (label && target.contains(label)) ? { kind: 'element', id, box: false, label } : { kind: 'element', id, box: false };
    }

    pressTarget(event) {
        const target = event.target;
        if (this.overlay?.contains(target)) {
            const handle = target.closest('[data-handle]');
            if (handle) {
                return { kind: 'handle', id: handle.getAttribute('data-id'), handle: handle.getAttribute('data-handle') };
            }
            const end = target.closest('[data-end]');
            if (end) {
                return { kind: 'end', id: end.getAttribute('data-id'), side: end.getAttribute('data-end') };
            }
            const route = target.closest('[data-route]');
            if (route) {
                return { kind: 'element', id: route.getAttribute('data-id'), box: false, route: { part: route.getAttribute('data-route'), index: Number(route.getAttribute('data-index')) } };
            }
            const arrow = target.closest('[data-arrow]');
            if (arrow) {
                return { kind: 'arrow', id: arrow.getAttribute('data-id'), side: arrow.getAttribute('data-arrow') };
            }
        }
        const port = target.closest?.('.mussel-diagram-port');
        if (port && this.canvas.contains(port) && this.options.connectEnabled && !this.panTool()) {
            const id = port.closest(ELEMENT_SELECTOR)?.getAttribute('data-id');
            const box = this.table.boxes.get(id);
            const definition = findPort(box, port.getAttribute('data-port'));
            const full = ((definition?.max ?? null) !== null) && (linksAt(this.table, id, definition.id, null) >= definition.max);
            if (box?.connectable && definition && !full) {
                return { kind: 'port', id, port: definition.id };
            }
        }
        return this.hit(event) ?? { kind: 'background' };
    }

    onPointerDown(event) {
        if (this.bar?.element.contains(event.target)) {
            return;
        }
        this.hideReason();
        if (this.picker) {
            if (this.picker.element.contains(event.target)) {
                return;
            }
            this.closePicker();
        }
        if (this.editor?.input.contains(event.target)) {
            return;
        }
        const defer = Boolean(this.editor) && this.mayPanWhileEditing(event);
        if (!defer) {
            this.focusRoot();
        } else if (event.pointerType !== 'touch') {
            event.preventDefault();
        }
        if (event.pointerType === 'touch') {
            this.touches.set(event.pointerId, { x: event.clientX, y: event.clientY });
            if (this.touches.size > 1) {
                this.startPinch(event);
                return;
            }
        }
        const pressed = event.target === this.cover ? this.underCover(event) : event.target;
        if (!this.placing && !this.options.picking && pressed?.closest?.(NO_DRAG_SELECTOR)) {
            return;
        }
        this.placedBefore = this.placed;
        this.placed = false;
        const panButton = (event.button === 1) || ((event.button === 0) && this.spaceDown);
        if (panButton) {
            if (this.options.panEnabled) {
                event.preventDefault();
                this.foldGesture();
                this.root.setPointerCapture(event.pointerId);
                this.pan = { pointerId: event.pointerId, x: event.clientX, y: event.clientY };
                this.root.classList.add('mussel-diagram-panning');
                this.captureCover(event.pointerId);
            }
            return;
        }
        if ((event.button !== 0) || this.press || this.drag) {
            return;
        }
        this.root.setPointerCapture(event.pointerId);
        this.foldGesture();
        const point = this.point(event);
        this.press = {
            pointerId: event.pointerId,
            hit: this.placing ? { kind: 'place' } : this.pressTarget(event),
            x: event.clientX,
            y: event.clientY,
            point,
            world: this.toWorld(point),
            toggle: event.shiftKey || event.ctrlKey || event.metaKey,
            shift: event.shiftKey,
            keys: { shift: event.shiftKey, ctrl: event.ctrlKey, alt: event.altKey, meta: event.metaKey },
            threshold: event.pointerType === 'touch' ? TOUCH_THRESHOLD : MOUSE_THRESHOLD,
            touch: event.pointerType === 'touch',
            focus: defer,
        };
        if (this.press.touch) {
            const press = this.press;
            startLongPress(press, () => this.longPress(press));
        }
    }

    onPointerMove(event) {
        this.lastPointer = this.point(event);
        if (event.pointerType !== 'touch') {
            this.aimLinking(event);
            this.aimPlacing(event);
        }
        if (this.touches.has(event.pointerId)) {
            this.touches.set(event.pointerId, { x: event.clientX, y: event.clientY });
            if (this.pinch) {
                this.updatePinch();
                return;
            }
        }
        if (this.pan?.pointerId === event.pointerId) {
            this.panTo(event);
            return;
        }
        if (this.press?.pointerId !== event.pointerId) {
            if (this.bar?.element.contains(event.target)) {
                this.clearHover();
            } else if (!this.press && !this.drag && !this.pan) {
                this.updateHover(event);
            }
            return;
        }
        if (!this.drag) {
            const press = this.press;
            const distance = Math.hypot(event.clientX - press.x, event.clientY - press.y);
            if (distance < press.threshold) {
                return;
            }
            clearTimeout(press.timer);
            press.pulled = true;
            if (press.consumed) {
                return;
            }
            if (press.touch && (press.hit.kind === 'place')) {
                this.press = null;
                this.startPan(event);
                return;
            }
            if (this.panTool()) {
                this.press = null;
                if (press.touch) {
                    this.startPan(event);
                } else if (this.startPan(event, press)) {
                    this.panTo(event);
                }
                return;
            }
            if (press.touch && (press.hit.kind === 'background') && !press.long) {
                this.press = null;
                this.startPan(event);
                return;
            }
            if (!press.touch && (press.hit.kind === 'background') && (this.linking || (this.options.backgroundDrag !== 'boxSelect'))) {
                this.press = null;
                if ((this.options.backgroundDrag !== 'none') && this.startPan(event, press)) {
                    this.panTo(event);
                }
                return;
            }
            this.focusPressed(press);
            if (!this.startDrag(press)) {
                return;
            }
            this.clearHover();
        }
        this.drag.point = this.point(event);
        this.drag.client = { clientX: event.clientX, clientY: event.clientY };
        this.drag.alt = event.altKey;
        this.drag.shift = event.shiftKey;
        this.requestFrame();
    }

    onPointerUp(event) {
        if (this.touches.delete(event.pointerId) && this.pinch) {
            if (this.touches.size < 2) {
                this.endPinch();
            }
            return;
        }
        if (this.pan?.pointerId === event.pointerId) {
            this.endPan();
            return;
        }
        if (this.press?.pointerId !== event.pointerId) {
            return;
        }
        const press = this.press;
        this.press = null;
        clearTimeout(press.timer);
        if (this.drag) {
            this.drag.point = this.point(event);
            this.drag.alt = event.altKey;
            this.drag.shift = event.shiftKey;
            this.finishDrag();
        } else if (!press.consumed && !(press.pulled && BUTTON_KINDS.has(press.hit.kind))) {
            this.focusPressed(press);
            if (press.hit.kind === 'place') {
                this.place(event, press);
                return;
            }
            if (press.long && (press.hit.kind === 'background') && this.options.contextMenu && !this.options.picking && this.dotnet) {
                if (this.options.selectionEnabled) {
                    this.setSelection([]);
                }
                this.requestMenu(null, { x: press.x, y: press.y }, 'touch');
                return;
            }
            this.click(press);
            this.notifyClick(press, false);
        }
    }

    onPointerCancel(event) {
        if (this.touches.delete(event.pointerId) && this.pinch) {
            if (this.touches.size < 2) {
                this.endPinch();
            }
            return;
        }
        if (this.pan?.pointerId === event.pointerId) {
            this.endPan();
        }
        if (this.press?.pointerId === event.pointerId) {
            clearTimeout(this.press.timer);
            this.press = null;
            this.cancelDrag();
        }
    }

    mayPanWhileEditing(event) {
        if ((event.button === 1) || (event.pointerType === 'touch')) {
            return true;
        }
        return (event.button === 0) && this.options.panEnabled && (this.panTool() || ((this.options.backgroundDrag === 'pan') && (this.pressTarget(event).kind === 'background')));
    }

    focusPressed(press) {
        if (press.focus) {
            press.focus = false;
            this.focusRoot();
        }
    }

    startPan(event, from = null) {
        if (!this.options.panEnabled) {
            return false;
        }
        this.foldGesture();
        this.pan = { pointerId: event.pointerId, x: from?.x ?? event.clientX, y: from?.y ?? event.clientY };
        this.root.classList.add('mussel-diagram-panning');
        this.captureCover(event.pointerId);
        return true;
    }

    captureCover(pointerId) {
        if (this.root.hasPointerCapture(pointerId)) {
            this.cover.setPointerCapture(pointerId);
        }
    }

    underCover(event) {
        return document.elementsFromPoint(event.clientX, event.clientY).find((e) => e !== this.cover) ?? null;
    }

    endPan() {
        this.pan = null;
        this.root.classList.remove('mussel-diagram-panning');
        this.settle();
    }

    panTo(event) {
        this.view = { ...this.view, x: this.view.x + (event.clientX - this.pan.x), y: this.view.y + (event.clientY - this.pan.y) };
        this.pan.x = event.clientX;
        this.pan.y = event.clientY;
        this.applyView();
    }

    longPress(press) {
        if ((this.press !== press) || this.drag || this.panTool()) {
            return;
        }
        press.long = true;
        const hit = press.hit;
        if ((hit.kind !== 'element') || !this.options.selectionEnabled) {
            return;
        }
        const id = this.selectionTarget(hit.id);
        if (!this.isSelectable(id)) {
            return;
        }
        press.consumed = true;
        this.focusPressed(press);
        this.toggleSelection(id);
    }

    selectionTarget(id, descends = false) {
        return this.options.selectionEnabled ? this.table.holderFirst(id, this.selection, this.schema.types, descends) : id;
    }

    isSelectable(id) {
        return Boolean((this.table.boxes.get(id) ?? this.table.links.get(id))?.selectable);
    }

    cancelTool() {
        if (this.options.picking) {
            this.sendPick(null);
        } else {
            this.setTool('select');
        }
    }

    sendPick(id) {
        if (this.dotnet) {
            this.track(this.answered(this.dotnet.invokeMethodAsync('OnPickedAsync', id, this.options.picking)).catch(() => { }));
        }
    }

    toggleSelection(id) {
        const next = new Set(this.selection);
        if (next.has(id)) {
            next.delete(id);
        } else {
            next.add(id);
        }
        this.setSelection([...next]);
    }

    startPinch(event) {
        if (this.pinch) {
            return;
        }
        this.root.setPointerCapture(event.pointerId);
        if (this.press) {
            clearTimeout(this.press.timer);
            this.press = null;
        }
        if (this.drag) {
            this.cancelDrag();
        }
        if (this.pan) {
            this.pan = null;
            this.root.classList.remove('mussel-diagram-panning');
        }
        this.foldGesture();
        const [first, second] = [...this.touches.values()];
        const rect = this.root.getBoundingClientRect();
        this.pinch = {
            ids: [...this.touches.keys()].slice(0, 2),
            distance: Math.max(1, Math.hypot(second.x - first.x, second.y - first.y)),
            mid: { x: ((first.x + second.x) / 2) - rect.left, y: ((first.y + second.y) / 2) - rect.top },
            rect,
        };
    }

    updatePinch() {
        const pinch = this.pinch;
        const first = this.touches.get(pinch.ids[0]);
        const second = this.touches.get(pinch.ids[1]);
        if (!first || !second) {
            return;
        }
        const mid = { x: ((first.x + second.x) / 2) - pinch.rect.left, y: ((first.y + second.y) / 2) - pinch.rect.top };
        const factor = Math.hypot(second.x - first.x, second.y - first.y) / pinch.distance;
        const k = this.options.zoomEnabled ? limitFactor(this.view.zoom, factor, this.options.minZoom, this.options.maxZoom) : 1;
        const to = this.options.panEnabled ? mid : pinch.mid;
        this.gesture = this.limitGesture({ k, x: to.x - (pinch.mid.x * k), y: to.y - (pinch.mid.y * k), point: to });
        this.stage.style.transform = `matrix(${k},0,0,${k},${this.gesture.x},${this.gesture.y})`;
        this.placeSelectionBar();
        this.refreshOverviews();
    }

    endPinch() {
        this.pinch = null;
        this.settle();
        const rest = [...this.touches][0];
        if (rest && this.options.panEnabled) {
            this.pan = { pointerId: rest[0], x: rest[1].x, y: rest[1].y };
            this.root.classList.add('mussel-diagram-panning');
        }
    }

    onContextMenu(event) {
        if (this.press?.touch || this.pinch || (this.touches.size > 0) || (event.pointerType === 'touch')) {
            event.preventDefault();
            return;
        }
        const target = event.target;
        if (!this.options.contextMenu || !this.dotnet || this.bar?.element.contains(target) || this.picker?.element.contains(target) || (!this.isSurface(target) && target?.closest?.(INPUT_SELECTOR))) {
            return;
        }
        event.preventDefault();
        if (this.drag || this.pan || this.external || this.options.picking || (target === this.cover)) {
            return;
        }
        if (this.press) {
            clearTimeout(this.press.timer);
            this.press = null;
        }
        const hit = this.pressTarget(event);
        const id = hit.kind === 'background' ? null : hit.id;
        if (this.options.selectionEnabled) {
            const target = id === null ? null : this.selectionTarget(id);
            if ((target === null) || !this.isSelectable(target)) {
                this.setSelection([]);
            } else if (!this.selection.has(target)) {
                this.setSelection([target]);
            }
        }
        this.requestMenu(id, { x: event.clientX, y: event.clientY }, event.pointerType === 'pen' ? 'pen' : 'mouse');
    }

    swallowKeyMenu() {
        this.releaseKeyMenu();
        const swallow = (e) => {
            e.preventDefault();
            e.stopPropagation();
            this.releaseKeyMenu();
        };
        document.addEventListener('contextmenu', swallow, true);
        this.keyMenu = { swallow, timer: setTimeout(() => this.releaseKeyMenu(), KEY_MENU_WINDOW) };
    }

    releaseKeyMenu() {
        const keyMenu = this.keyMenu;
        if (!keyMenu) {
            return;
        }
        this.keyMenu = null;
        clearTimeout(keyMenu.timer);
        document.removeEventListener('contextmenu', keyMenu.swallow, true);
    }

    requestMenu(id, client, input) {
        this.foldGesture();
        const origin = this.root.getBoundingClientRect();
        this.sendMenu(id, this.toWorld({ x: client.x - origin.left, y: client.y - origin.top }), { left: client.x, top: client.y, width: 0, height: 0 }, input);
    }

    requestKeyMenu() {
        this.arrive();
        const origin = this.root.getBoundingClientRect();
        const bounds = this.selection.size > 0 ? this.selectionBounds() : null;
        if (bounds) {
            const visible = clipRect(screenRect(bounds, this.view, null), this.size);
            const center = this.centerPoint();
            const anchor = visible
                ? { left: origin.left + visible.left, top: origin.top + visible.top, width: visible.right - visible.left, height: visible.bottom - visible.top }
                : { left: origin.left + center.x, top: origin.top + center.y, width: 0, height: 0 };
            this.sendMenu(null, { x: bounds.x + (bounds.w / 2), y: bounds.y + (bounds.h / 2) }, anchor, 'keyboard');
            return;
        }
        const point = this.pointerInView() ?? this.centerPoint();
        this.sendMenu(null, this.toWorld(point), { left: origin.left + point.x, top: origin.top + point.y, width: 0, height: 0 }, 'keyboard');
    }

    sendMenu(id, world, anchor, input) {
        const selection = this.selectionArgument();
        this.selectionNumber++;
        this.answered(this.dotnet.invokeMethodAsync('OnContextMenuAsync', id, selection, this.selectionNumber, world.x, world.y, anchor.left, anchor.top, anchor.width, anchor.height, input)).catch(() => {
            this.sentSelection = null;
        });
    }

    selectionBounds() {
        if (this.barBounds === undefined) {
            this.barBounds = this.measureSelection();
        }
        return this.barBounds;
    }

    measureSelection() {
        let left = Number.POSITIVE_INFINITY;
        let top = Number.POSITIVE_INFINITY;
        let right = Number.NEGATIVE_INFINITY;
        let bottom = Number.NEGATIVE_INFINITY;
        const include = (x, y, w, h) => {
            left = Math.min(left, x);
            top = Math.min(top, y);
            right = Math.max(right, x + w);
            bottom = Math.max(bottom, y + h);
        };
        for (const id of this.selection) {
            const box = this.table.boxes.get(id);
            if (box) {
                include(box.x, box.y, box.w, box.h);
                continue;
            }
            if (!this.table.links.has(id)) {
                continue;
            }
            const known = this.marked.get(id);
            const element = known?.isConnected ? known : this.element(id);
            const points = routePoints(element?.querySelector('.mussel-diagram-link-hit')?.getAttribute('d'));
            if (points.length > 0) {
                for (const point of points) {
                    include(point.x, point.y, 0, 0);
                }
                continue;
            }
            const ends = elementBounds(this.table, [id]);
            if (ends) {
                include(ends.x, ends.y, ends.width, ends.height);
            }
        }
        return left <= right ? { x: left, y: top, w: right - left, h: bottom - top } : null;
    }

    connectBar() {
        const element = this.options.selectionBar ? this.root.querySelector(':scope > .mussel-diagram-selection-bar') : null;
        if (element === (this.bar?.element ?? null)) {
            return;
        }
        this.disconnectBar();
        if (!element) {
            return;
        }
        const bar = { element, width: 0, height: 0, shown: false, transform: '', mutations: null, sizes: null };
        bar.mutations = new MutationObserver(() => this.placeSelectionBar());
        bar.mutations.observe(element, { attributes: true, attributeFilter: ['data-selection'], childList: true, subtree: true });
        bar.sizes = new ResizeObserver((entries) => {
            const size = entries[entries.length - 1].borderBoxSize?.[0];
            bar.width = size ? size.inlineSize : element.offsetWidth;
            bar.height = size ? size.blockSize : element.offsetHeight;
            this.placeSelectionBar();
        });
        bar.sizes.observe(element);
        this.bar = bar;
    }

    disconnectBar() {
        const bar = this.bar;
        if (!bar) {
            return;
        }
        this.bar = null;
        bar.mutations.disconnect();
        bar.sizes.disconnect();
        bar.element.style.transform = '';
        bar.element.style.visibility = '';
    }

    placeSelectionBar() {
        if (this.options.selectionBar && !this.bar?.element.isConnected) {
            this.connectBar();
        }
        const bar = this.bar;
        if (!bar) {
            return;
        }
        const ready = (bar.width > 0) && (bar.height > 0) && (Number(bar.element.getAttribute('data-selection')) >= this.selectionMark);
        const idle = !this.drag && !this.linking && !this.nudge && !this.editor && !this.picker && !this.external && !this.placing && !this.options.picking;
        const bounds = ready && idle && (this.selection.size > 0) ? this.selectionBounds() : null;
        const rect = bounds ? screenRect(bounds, this.view, this.gesture) : null;
        const shown = Boolean(rect) && (clipRect(rect, this.size) !== null);
        if (shown) {
            const { left, top } = barPlacement(rect, bar.width, bar.height, this.size);
            const transform = `translate(${left}px,${top}px)`;
            if (bar.transform !== transform) {
                bar.transform = transform;
                bar.element.style.transform = transform;
            }
        }
        if (bar.shown !== shown) {
            bar.shown = shown;
            bar.element.style.visibility = shown ? 'visible' : '';
        }
    }

    click(press) {
        const hit = press.hit;
        if (press.touch && (hit.kind !== 'arrow')) {
            this.clearHover();
        }
        if (this.options.picking) {
            if (hit.id) {
                this.sendPick(hit.id);
            }
            return;
        }
        if (hit.kind === 'badge') {
            if (this.dotnet) {
                this.track(this.answered(this.dotnet.invokeMethodAsync('OnBadgeClickedAsync', hit.id, hit.index)).catch(() => { }));
            }
            return;
        }
        if (hit.kind === 'collapse') {
            if (this.dotnet) {
                this.track(this.answered(this.dotnet.invokeMethodAsync('ToggleCollapseAsync', hit.id, this.table.version)).catch(() => { }));
            }
            return;
        }
        if (hit.kind === 'button') {
            if (this.dotnet) {
                this.track(this.answered(this.dotnet.invokeMethodAsync('OnElementButtonClickedAsync', hit.id, hit.name)).catch(() => { }));
            }
            return;
        }
        if (this.panTool()) {
            return;
        }
        if (this.linking) {
            this.clickLinking(press);
            return;
        }
        if (this.connectTool() && this.options.connectEnabled && ((hit.kind === 'port') || ((hit.kind === 'element') && hit.box))) {
            this.startLinking(press);
            return;
        }
        if ((hit.kind === 'port') || (hit.kind === 'arrow')) {
            const box = this.table.boxes.get(hit.id);
            const port = findPort(box, hit.port);
            const side = hit.kind === 'arrow' ? hit.side : port?.side;
            if (box && side) {
                this.openPicker({ element: hit.id, port: hit.port ?? null }, { kind: 'beside', box, side, port }, press.point);
            }
            return;
        }
        if ((hit.kind === 'handle') || (hit.kind === 'end') || !this.options.selectionEnabled) {
            return;
        }
        const id = hit.kind === 'element' ? this.selectionTarget(hit.id, !press.toggle) : null;
        if (!this.isSelectable(id)) {
            if (!press.toggle) {
                this.setSelection([]);
            }
            return;
        }
        if (press.toggle) {
            this.toggleSelection(id);
        } else {
            this.setSelection([id]);
            if (press.touch) {
                this.showTouchArrows(id);
            }
        }
    }

    showTouchArrows(id) {
        const box = this.table.boxes.get(id);
        if (!this.options.connectEnabled || this.waiting || !box?.whole || !box.connectable || (box.kind === 'overlay')) {
            return;
        }
        this.hover = { id, shown: true, timer: 0 };
        this.drawSelection();
    }

    select(ids, seen) {
        if (seen < this.selectionNumber) {
            return;
        }
        if (changedSelection(ids, this.selection)) {
            this.flushNudge();
        }
        this.selectionMark = seen;
        const known = (id) => this.table.boxes.has(id) || this.table.links.has(id);
        this.selection = new Set(ids.filter(known));
        this.awaitedSelection = new Set(ids.filter((id) => !known(id)));
        this.selectWhenAdded = null;
        for (const entry of this.pending) {
            entry.sends = null;
        }
        this.drawSelection();
        this.syncSink();
    }

    setSelection(ids) {
        const awaiting = Boolean(this.awaitedSelection?.size);
        this.awaitedSelection = null;
        const next = new Set(ids);
        if (!awaiting && (next.size === this.selection.size) && [...next].every((id) => this.selection.has(id))) {
            return;
        }
        this.flushNudge();
        this.selection = next;
        this.drawSelection();
        if (this.dotnet) {
            this.sentSelection = new Set(next);
            this.selectionSends++;
            this.sendSelection([...next]);
        }
        this.syncSink();
    }

    sendSelection(ids) {
        this.selectionNumber++;
        this.selectionMark = this.selectionNumber;
        this.track(this.answered(this.dotnet.invokeMethodAsync('OnSelectionChangedAsync', ids, this.selectionNumber)).catch(() => {
            this.sentSelection = null;
        }), this.selectionsInFlight).then(() => {
            this.markSelection();
            this.afterAnswer();
        });
    }

    pruneSelection() {
        const kept = [...this.selection].filter((id) => this.table.boxes.has(id) || this.table.links.has(id));
        if (kept.length !== this.selection.size) {
            this.selection = new Set(kept);
        }
        this.drawSelection();
    }

    markSelection() {
        const next = new Map();
        for (const id of this.selection) {
            const known = this.marked.get(id);
            const element = known?.isConnected ? known : this.element(id);
            if (element) {
                next.set(id, element);
                if (!element.hasAttribute('data-selected')) {
                    element.setAttribute('data-selected', '');
                }
            }
        }
        for (const [id, element] of this.marked) {
            if (next.get(id) !== element) {
                element.removeAttribute('data-selected');
            }
        }
        this.marked = next;
        const missing = next.size < this.selection.size;
        if (missing !== this.watchingDrawn) {
            this.watchingDrawn = missing;
            if (missing) {
                this.drawnObserver.observe(this.canvas, { childList: true, subtree: true });
            } else {
                this.drawnObserver.disconnect();
            }
        }
    }

    drawSelection() {
        if (!this.overlay) {
            return;
        }
        const zoom = this.view.zoom;
        this.drawnZoom = zoom;
        const drag = this.drag;
        const nudge = this.nudge;
        const shifted = drag?.kind === 'move' ? drag : nudge;
        if (!drag) {
            this.markSelection();
        }
        const pad = SELECTION_PADDING / zoom;
        const frames = [];
        for (const id of this.selection) {
            const box = this.table.boxes.get(id);
            if (!box) {
                continue;
            }
            const overlay = box.kind === 'overlay';
            const moved = shifted?.live && (shifted.moving.has(id) || (overlay && framesOnly(box, shifted.moving)));
            frames.push(svg('rect', {
                class: overlay ? 'mussel-diagram-selection mussel-diagram-selection-overlay' : 'mussel-diagram-selection',
                x: (box.x + (moved ? shifted.dx : 0)) - pad,
                y: (box.y + (moved ? shifted.dy : 0)) - pad,
                width: box.w + (pad * 2),
                height: box.h + (pad * 2),
            }));
        }
        if (shifted && !shifted.live) {
            const { bounds } = shifted;
            shifted.frame = svg('rect', { class: 'mussel-diagram-drag-frame', x: bounds.x + shifted.dx, y: bounds.y + shifted.dy, width: bounds.w, height: bounds.h });
            frames.push(shifted.frame);
        }
        this.layers.selection.replaceChildren(...frames);
        this.drawHandles();
        this.drawArrows();
        this.barBounds = undefined;
        this.placeSelectionBar();
        this.refreshOverviews();
    }

    drawHandles() {
        const handles = [];
        if (!this.drag && !this.nudge && !this.panTool()) {
            handles.push(...this.routeHandles());
            for (const id of this.selection) {
                const box = this.table.boxes.get(id);
                const link = this.table.links.get(id);
                if (box?.resizable && this.options.resizeEnabled) {
                    handles.push(...this.resizeHandles(box));
                } else if (link?.connectable && this.options.connectEnabled) {
                    handles.push(...this.endHandles(link));
                }
            }
        }
        this.layers.handles.replaceChildren(...handles);
    }

    refreshHandles() {
        if ([...this.selection].some((id) => this.table.boxes.has(id) || this.table.links.has(id))) {
            this.drawHandles();
        }
    }

    refreshRouteHandles() {
        if ((this.selection.size === 1) && this.table.links.has([...this.selection][0])) {
            this.drawHandles();
        }
    }

    drawArrows() {
        this.layers.arrows.replaceChildren(...this.arrowElements());
    }

    resizeHandles(box) {
        const size = HANDLE_SIZE / this.view.zoom;
        return resizePlaces(box, this.view.zoom, this.badgeZones(box.id, ':scope > .mussel-diagram-badge[data-clickable]').concat(this.buttonZones(box))).map(({ handle, x, y }) => svg('rect', {
            class: `mussel-diagram-handle mussel-diagram-handle-${handle}`,
            'data-id': box.id,
            'data-handle': handle,
            x: x - (size / 2),
            y: y - (size / 2),
            width: size,
            height: size,
        }));
    }

    endHandles(link) {
        const source = this.table.boxes.get(drawnSource(link));
        const target = this.table.boxes.get(drawnTarget(link));
        if (!source || !target || (!link.sourceBand && !this.table.boxes.get(link.source)?.connectable) || (!link.targetBand && !this.table.boxes.get(link.target)?.connectable)) {
            return [];
        }
        const points = link.route ? pointsFrom(link.route) : this.automaticRoute(link, source, target);
        const radius = HANDLE_SIZE / 2 / this.view.zoom;
        return [['source', points[0], link.sourceBand], ['target', points[points.length - 1], link.targetBand]].filter(([, , band]) => !band).map(([side, point]) => svg('circle', {
            class: 'mussel-diagram-handle mussel-diagram-end-handle',
            'data-id': link.id,
            'data-end': side,
            cx: point.x,
            cy: point.y,
            r: radius,
        }));
    }

    editableRoute() {
        const [id] = this.selection;
        const link = this.table.links.get(id);
        if ((this.selection.size !== 1) || !link?.movable || !this.options.moveEnabled || (link.form === 'curved') || link.sourceBand || link.targetBand) {
            return null;
        }
        const [source, target] = [this.table.boxes.get(drawnSource(link)), this.table.boxes.get(drawnTarget(link))];
        const [sourcePort, targetPort] = shownPorts(link, source, target);
        const element = this.marked.get(id);
        if (!source || !target || source.folded || target.folded || !element?.isConnected) {
            return null;
        }
        const points = link.route ? pointsFrom(link.route) : cornersOf(element.querySelector(':scope > .mussel-diagram-link-hit')?.getAttribute('d'));
        return (points.length >= 2) && (points.length <= ROUTE_LIMIT)
            ? { link, points, element, source: { box: source, port: sourcePort, former: source }, target: { box: target, port: targetPort, former: target } }
            : null;
    }

    routeHandles() {
        const route = this.editableRoute();
        if (!route) {
            return [];
        }
        const { link, points, element, source, target } = route;
        const zoom = this.view.zoom;
        const zones = this.labelZones(link.id, element);
        const handles = [];
        const add = (part, index, name, at, w, h) => handles.push(svg('rect', {
            class: `mussel-diagram-handle mussel-diagram-route-${name}`,
            'data-id': link.id,
            'data-route': part,
            'data-index': index,
            x: at.x - (w / 2),
            y: at.y - (h / 2),
            width: w,
            height: h,
        }));
        const addBetween = (part, index, name, from, to, w, h) => {
            const [padX, padY] = [(w / 2) + (SEGMENT_GAP / zoom), (h / 2) + (SEGMENT_GAP / zoom)];
            const at = handlePlace(from, to, SEGMENT_MARGIN / zoom, zones.map((zone) => ({ left: zone.left - padX, top: zone.top - padY, right: zone.right + padX, bottom: zone.bottom + padY })));
            if (at) {
                add(part, index, name, at, w, h);
            }
        };
        const [length, width, size] = [SEGMENT_LENGTH / zoom, SEGMENT_WIDTH / zoom, HANDLE_SIZE / zoom];
        if (link.form === 'straight') {
            points.slice(1).forEach((to, i) => addBetween('add', i, 'add', points[i], to, width, width));
            points.slice(1, -1).forEach((at, i) => add('bend', i + 1, 'bend', at, size, size));
        } else {
            segmentsOfRoute(points).forEach(({ horizontal, at, from, to }, i) => {
                if (moveSegment(points, i, at, source, target, link.stub)) {
                    addBetween('segment', i, horizontal ? 'horizontal' : 'vertical', from, to, horizontal ? length : width, horizontal ? width : length);
                }
            });
        }
        return handles;
    }

    labelZones(id, element) {
        const zones = [];
        const add = (left, top, w, h) => zones.push({ left, top, right: left + w, bottom: top + h });
        for (const group of element.querySelectorAll(':scope > .mussel-diagram-link-label')) {
            const box = group.musselBox;
            if (box) {
                const at = translateOf(group.getAttribute('transform'));
                const offset = translateOf(group.querySelector(':scope > .mussel-diagram-link-label-body')?.getAttribute('transform'));
                add(at.x + offset.x - (box.w / 2), at.y + offset.y - (box.h / 2), box.w, box.h);
            }
        }
        return zones.concat(this.badgeZones(id, ':scope > .mussel-diagram-badge'));
    }

    badgeZones(id, selector) {
        const badges = this.badgeSet(id);
        const at = translateOf(badges?.getAttribute('transform'));
        return [...badges?.querySelectorAll(selector) ?? []].map((badge) => {
            const offset = translateOf(badge.getAttribute('transform'));
            const width = Number(badge.querySelector(':scope > .mussel-diagram-badge-frame')?.getAttribute('width')) || BADGE_SIZE;
            const [left, top] = [at.x + offset.x, at.y + offset.y - (BADGE_SIZE / 2)];
            return { left, top, right: left + width, bottom: top + BADGE_SIZE };
        });
    }

    buttonZones(box) {
        return [...this.element(box.id)?.querySelectorAll(':scope > .mussel-diagram-button') ?? []].map((button) => {
            const at = translateOf(button.getAttribute('transform'));
            const [left, top] = [box.x + at.x, box.y + at.y];
            return { left, top, right: left + BUTTON_SIZE, bottom: top + BUTTON_SIZE };
        });
    }

    arrowElements() {
        if (!this.hover?.shown) {
            return [];
        }
        const box = this.table.boxes.get(this.hover.id);
        if (!box) {
            return [];
        }
        const offset = ARROW_OFFSET / this.view.zoom;
        const size = ARROW_SIZE / this.view.zoom;
        const reaches = this.reachesOf(this.element(box.id));
        this.hover.reach = Math.max(0, ...reaches.values());
        return SIDES.map((side) => {
            const base = portPosition(box, side, 0.5, offset + (reaches.get(side) ?? 0));
            const tip = stepOut(base, side, size);
            const across = isHorizontal(side) ? { x: 0, y: size } : { x: size, y: 0 };
            const d = `M${tip.x},${tip.y}L${base.x + across.x},${base.y + across.y}L${base.x - across.x},${base.y - across.y}Z`;
            return svg('path', { class: 'mussel-diagram-arrow', 'data-id': box.id, 'data-arrow': side, d });
        });
    }

    reachesOf(element) {
        const reaches = new Map();
        const collapse = element?.querySelector(':scope > .mussel-diagram-collapse')?.getAttribute('data-side');
        if (collapse) {
            reaches.set(collapse, COLLAPSE_SIZE);
        }
        for (const button of element?.querySelectorAll(':scope > .mussel-diagram-button') ?? []) {
            reaches.set(button.getAttribute('data-side'), Number(button.getAttribute('data-reach')));
        }
        return reaches;
    }

    boxAt(point, filter, overlays) {
        let best = null;
        let bestRank = -1;
        let bestDepth = -1;
        const depths = new Map();
        for (const box of this.table.boxes.values()) {
            if (((box.kind === 'overlay') && !overlays) || !contains(box, point) || (filter && !filter(box))) {
                continue;
            }
            const rank = box.kind === 'node' ? 2 : (box.kind === 'overlay' ? 1 : 0);
            const depth = rank === 0 ? this.table.depth(box.id, depths) : 0;
            if ((rank > bestRank) || ((rank === bestRank) && (depth >= bestDepth))) {
                best = box;
                bestRank = rank;
                bestDepth = depth;
            }
        }
        return best;
    }

    hitBoxAt(point, filter, overlays) {
        const edge = (SELECTION_PADDING + 2) / this.view.zoom;
        return this.boxAt(point, (box) => {
            if (filter && !filter(box)) {
                return false;
            }
            if ((box.kind === 'node') || box.folded) {
                return true;
            }
            const header = this.schema.types.get(box.type)?.padding?.[1] ?? 0;
            return (point.x - box.x <= edge) || (box.x + box.w - point.x <= edge) || (point.y - box.y <= Math.max(edge, header)) || (box.y + box.h - point.y <= edge);
        }, overlays);
    }

    updateHover(event) {
        if (!this.options.connectEnabled || this.waiting || this.linking || this.placing || this.panTool()) {
            this.clearHover();
            return;
        }
        const world = this.toWorld(this.point(event));
        const current = this.hover ? this.table.boxes.get(this.hover.id) : null;
        const margin = ((ARROW_OFFSET + (ARROW_SIZE * 2)) / this.view.zoom) + (this.hover?.reach ?? 0);
        const near = current && contains({ x: current.x - margin, y: current.y - margin, w: current.w + (margin * 2), h: current.h + (margin * 2) }, world);
        const box = near ? this.innerBoxAt(current, event.target, world) : this.hitBoxAt(world, (b) => b.whole && b.connectable);
        if (near && this.hover.shown) {
            this.aimHover(box?.id);
        } else if (box || !near) {
            this.clearHover();
            if (box) {
                this.hover = { id: box.id, shown: false, timer: setTimeout(() => this.showArrows(box.id), ARROW_DELAY) };
            }
        }
    }

    innerBoxAt(outer, target, world) {
        if ((outer.kind === 'node') || this.layers.arrows.contains(target)) {
            return null;
        }
        const box = this.hitBoxAt(world, (b) => b.whole && b.connectable);
        return box && this.table.ancestors(box.id).includes(outer.id) ? box : null;
    }

    aimHover(id) {
        if (id !== this.hover.next) {
            clearTimeout(this.hover.timer);
            this.hover.next = id;
            this.hover.timer = id ? setTimeout(() => this.showArrows(id), ARROW_SWITCH_DELAY) : 0;
        }
    }

    showArrows(id) {
        if (this.drag || this.nudge || this.press) {
            this.clearHover();
            return;
        }
        this.hover = { id, shown: true, timer: 0 };
        this.drawArrows();
    }

    clearHover() {
        if (!this.hover) {
            return;
        }
        clearTimeout(this.hover.timer);
        const shown = this.hover.shown;
        this.hover = null;
        if (shown) {
            this.drawArrows();
        }
    }

    followScroll() {
        if (this.drag) {
            this.drag.point = this.point(this.drag.client);
            this.requestFrame();
        }
    }

    requestFrame() {
        if (!this.frameRequest) {
            this.frameRequest = requestAnimationFrame(() => {
                this.frameRequest = 0;
                this.renderDrag();
            });
        }
    }

    edgeSpeed(point) {
        if (!this.options.panEnabled) {
            return { x: 0, y: 0 };
        }
        const axis = (value, size) => {
            if (value < EDGE_ZONE) {
                return -EDGE_SPEED * Math.min(1, (EDGE_ZONE - value) / EDGE_ZONE);
            }
            if (value > size - EDGE_ZONE) {
                return EDGE_SPEED * Math.min(1, (value - (size - EDGE_ZONE)) / EDGE_ZONE);
            }
            return 0;
        };
        return { x: axis(point.x, this.size.width), y: axis(point.y, this.size.height) };
    }

    aimPan(aims, point, threshold) {
        const speed = this.edgeSpeed(point);
        return { x: aimAxis(aims.x, speed.x, point.x, threshold), y: aimAxis(aims.y, speed.y, point.y, threshold) };
    }

    beginDrag(drag) {
        this.endLinking();
        this.drag = drag;
        this.watchDrawn(drag);
    }

    watchDrawn(state) {
        state.watcher = new MutationObserver(() => this.followDrawn(state));
        state.watcher.observe(this.canvas, { childList: true, subtree: true });
    }

    followDrawn(state) {
        if (state === this.external) {
            if (state.inside) {
                this.updateExternal(state);
            }
            return;
        }
        if (state === this.placing) {
            this.requestFrame();
            return;
        }
        if (state.links) {
            this.collectMoved(state);
        }
        if (state === this.nudge) {
            this.showNudge(state);
            return;
        }
        if (state.targets) {
            this.revealPorts(state);
        }
        if (state.kind === 'move') {
            this.markTarget(state);
        }
        this.requestFrame();
    }

    startDrag(press) {
        const hit = press.hit;
        const editing = hit.kind !== 'background';
        if (editing && this.waiting) {
            return false;
        }
        let started = false;
        switch (hit.kind) {
            case 'element':
                if (hit.box && this.connectTool()) {
                    started = this.startConnectFrom(press);
                } else if (hit.box || (!hit.route && (this.selectionTarget(hit.id) !== hit.id))) {
                    started = this.startMove(press);
                } else {
                    started = hit.route ? this.startRoute(press) : (Boolean(hit.label) && this.startLabelMove(press));
                }
                break;
            case 'handle':
                started = this.startResize(press);
                break;
            case 'port':
                started = this.startConnect(press, { element: hit.id, port: hit.port }, null);
                break;
            case 'arrow':
                started = this.startConnect(press, { element: hit.id, port: null }, hit.side);
                break;
            case 'end':
                started = this.startReconnect(press);
                break;
            case 'place':
                started = this.startPlacingSize(press);
                break;
            case 'badge':
            case 'collapse':
            case 'button':
                if (this.table.boxes.has(hit.id)) {
                    started = this.connectTool() ? this.startConnectFrom(press) : this.startMove(press);
                }
                break;
            default:
                started = this.startBoxSelection(press);
                break;
        }
        if (started) {
            this.drag.point = press.point;
            this.drag.client = { clientX: press.x, clientY: press.y };
            this.drag.threshold = press.threshold;
            this.drag.aims = panAims();
            this.aimPan(this.drag.aims, press.point, press.threshold);
            this.drag.cursor = this.drag.copy ? 'mussel-diagram-copying' : ({ move: 'mussel-diagram-dragging', label: 'mussel-diagram-dragging', route: this.drag.segment ? `mussel-diagram-resizing-${this.drag.segment.horizontal ? 'n' : 'e'}` : 'mussel-diagram-dragging', resize: `mussel-diagram-resizing-${this.drag.handle}`, select: 'mussel-diagram-selecting' }[this.drag.kind] ?? null);
            if (this.drag.cursor) {
                this.root.classList.add(this.drag.cursor);
            }
            this.captureCover(press.pointerId);
            this.placeSelectionBar();
        }
        return started;
    }

    renderDrag() {
        const drag = this.drag;
        if (!drag) {
            this.renderLinking();
            this.renderPlacing();
            return;
        }
        const speed = this.aimPan(drag.aims, drag.point, drag.threshold);
        if ((speed.x !== 0) || (speed.y !== 0)) {
            this.view = { ...this.view, x: this.view.x - speed.x, y: this.view.y - speed.y };
            this.applyView();
            this.requestFrame();
            this.scheduleSettle();
        }
        drag.world = this.toWorld(drag.point);
        switch (drag.kind) {
            case 'move':
                this.updateMove(drag);
                break;
            case 'label':
                this.updateLabelMove(drag);
                break;
            case 'route':
                this.updateRoute(drag);
                break;
            case 'resize':
                this.updateResize(drag);
                break;
            case 'place':
                this.updatePlacingSize(drag);
                break;
            case 'connect':
            case 'reconnect':
                this.updateConnect(drag);
                break;
            default:
                this.updateBoxSelection(drag);
                break;
        }
    }

    finishDrag() {
        const drag = this.drag;
        if (!drag) {
            return;
        }
        this.drag = null;
        cancelAnimationFrame(this.frameRequest);
        this.frameRequest = 0;
        drag.world = this.toWorld(drag.point);
        switch (drag.kind) {
            case 'move':
                this.updateMove(drag);
                break;
            case 'label':
                drag.points = this.labelLine(drag.link) ?? drag.points;
                this.updateLabelMove(drag);
                break;
            case 'route':
                this.updateRoute(drag);
                break;
            case 'resize':
                this.updateResize(drag);
                break;
            case 'place':
                this.updatePlacingSize(drag);
                break;
            case 'connect':
            case 'reconnect':
                this.updateConnect(drag);
                break;
            default:
                break;
        }
        this.endDragState(drag);
        this.flushSettle(drag);
        this.clearMarks();
        this.layers.guides.replaceChildren();
        this.layers.candidates.replaceChildren();
        this.hideReason();
        switch (drag.kind) {
            case 'move':
                this.finishMove(drag);
                break;
            case 'label':
                this.finishLabelMove(drag);
                break;
            case 'route':
                this.finishRoute(drag);
                break;
            case 'resize':
                this.finishResize(drag);
                break;
            case 'place':
                this.commitPlacing(drag.placing, drag.press);
                break;
            case 'connect':
            case 'reconnect':
                this.finishConnect(drag);
                break;
            default:
                this.finishBoxSelection(drag);
                break;
        }
        this.drawSelection();
    }

    cancelDrag(hold = false) {
        const drag = this.drag;
        if (!drag) {
            return;
        }
        this.markSplit(drag, null);
        cancelAnimationFrame(this.frameRequest);
        this.frameRequest = 0;
        this.drag = null;
        if (hold && this.press) {
            this.press.consumed = true;
        } else {
            this.press = null;
        }
        if (drag.written) {
            this.restoreDrag(drag);
        }
        this.endDragState(drag);
        this.flushSettle();
        this.clearMarks();
        this.layers.guides.replaceChildren();
        this.layers.candidates.replaceChildren();
        this.layers.preview.replaceChildren();
        this.hideReason();
        this.drawSelection();
        if (drag.kind === 'place') {
            this.requestFrame();
        }
    }

    endDragState(drag) {
        this.root.classList.remove('mussel-diagram-connecting');
        if (drag.cursor) {
            this.root.classList.remove(drag.cursor);
        }
        this.setNotAllowed(false);
        drag.watcher.disconnect();
        this.concealPorts(drag);
        drag.reconnecting?.removeAttribute('data-reconnecting');
    }

    save(saved, element, attribute) {
        if (!element) {
            return;
        }
        let entry = saved.get(element);
        if (!entry) {
            entry = new Map();
            saved.set(element, entry);
        }
        if (!entry.has(attribute)) {
            entry.set(attribute, element.getAttribute(attribute));
        }
    }

    mark(element, attribute) {
        if (element && !element.hasAttribute(attribute)) {
            element.setAttribute(attribute, '');
            this.marks.push([element, attribute]);
        }
    }

    clearMarks() {
        for (const [element, attribute] of this.marks) {
            element.removeAttribute(attribute);
        }
        this.marks = [];
    }

    snapLines(excluded) {
        if (!this.options.snapToElements) {
            return { x: [], y: [] };
        }
        const area = this.visibleArea();
        const boxes = [];
        for (const box of this.table.boxes.values()) {
            if ((box.kind === 'overlay') || excluded.has(box.id)) {
                continue;
            }
            if ((box.x + box.w < area.x) || (box.x > area.x + area.w) || (box.y + box.h < area.y) || (box.y > area.y + area.h)) {
                continue;
            }
            boxes.push(box);
        }
        return collectLines(boxes);
    }

    snapAxisOrGrid(lines, values, anchor, alt) {
        if (alt) {
            return { delta: 0, line: null };
        }
        const element = this.options.snapToElements ? snapAxis(lines, values, this.options.snapTolerance / this.view.zoom) : null;
        if (element) {
            return { delta: element.delta, line: element.value };
        }
        if (this.options.snapToGrid && (anchor !== null)) {
            return { delta: gridSnap(anchor, this.options.gridSize) - anchor, line: null };
        }
        return { delta: 0, line: null };
    }

    drawGuides(drag, rect) {
        const guides = [];
        if (!drag.alt) {
            const xs = [rect.x, rect.x + (rect.w / 2), rect.x + rect.w];
            const ys = [rect.y, rect.y + (rect.h / 2), rect.y + rect.h];
            for (const line of drag.snappedX ? matchingLines(drag.lines.x, xs) : []) {
                const top = Math.min(rect.y, line.box.y);
                const bottom = Math.max(rect.y + rect.h, line.box.y + line.box.h);
                guides.push(svg('line', { class: 'mussel-diagram-guide', x1: line.value, y1: top, x2: line.value, y2: bottom }));
            }
            for (const line of drag.snappedY ? matchingLines(drag.lines.y, ys) : []) {
                const left = Math.min(rect.x, line.box.x);
                const right = Math.max(rect.x + rect.w, line.box.x + line.box.w);
                guides.push(svg('line', { class: 'mussel-diagram-guide', x1: left, y1: line.value, x2: right, y2: line.value }));
            }
        }
        this.layers.guides.replaceChildren(...guides);
    }

    startMove(press) {
        if (!this.options.moveEnabled) {
            return false;
        }
        const pressed = this.selectionTarget(press.hit.id);
        let ids = [...this.selection];
        if (!this.selection.has(pressed)) {
            if (this.options.selectionEnabled && this.table.boxes.get(pressed)?.selectable) {
                this.setSelection([pressed]);
            }
            ids = [pressed];
        }
        const movable = ids.filter((id) => this.table.boxes.get(id)?.movable);
        const outermost = this.table.outermost(movable, new Set(movable));
        const roots = outermost.length > 1 ? outermost.filter((id) => !this.table.boxes.get(id)?.attachment) : outermost;
        if (roots.length === 0) {
            return false;
        }
        const copy = this.mac ? press.keys.meta : press.keys.ctrl;
        const moving = this.table.movingSet(roots);
        const live = !copy && (moving.size <= this.options.livePreviewLimit);
        const links = this.table.linksOf(moving);
        const basis = this.moveBasis(roots, moving, pressed);
        if (!basis) {
            return false;
        }
        this.beginDrag({
            kind: 'move',
            copy,
            roots,
            moving,
            live,
            moved: live ? roots : [],
            links,
            pressed,
            ...basis,
            startWorld: press.world,
            dx: 0,
            dy: 0,
            saved: new Map(),
            written: new Map(),
            startVersion: this.table.version,
            elements: new Map(),
            badgeSets: new Map(),
            paths: new Map(),
            target: undefined,
        });
        this.takeMoved(this.drag);
        return true;
    }

    takeMoved(state) {
        this.collectMoved(state);
        if ((state.elements.size < state.moving.size) || [...state.paths.values()].some((paths) => !paths.hit)) {
            this.tellGrasp();
        }
    }

    collectMoved(state) {
        const elements = firstById(this.canvas.querySelectorAll('[data-id]'), 'id');
        const badgeSets = firstById(this.badgeLayer?.querySelectorAll(':scope > [data-for]') ?? [], 'for');
        for (const id of state.moving) {
            const element = elements.get(id);
            if (element) {
                state.elements.set(id, element);
                this.save(state.saved, element, 'transform');
            }
            const set = badgeSets.get(id);
            if (set) {
                state.badgeSets.set(id, set);
                this.save(state.saved, set, 'transform');
            }
        }
        for (const link of state.links) {
            state.paths.set(link.id, this.linkPaths(state.saved, elements.get(link.id) ?? null, badgeSets.get(link.id) ?? null));
        }
    }

    moveBasis(roots, moving, pressedId) {
        const boxes = [...moving].map((id) => this.table.boxes.get(id)).filter((b) => b && (b.kind !== 'overlay'));
        if (boxes.length === 0) {
            return null;
        }
        const left = Math.min(...boxes.map((b) => b.x));
        const top = Math.min(...boxes.map((b) => b.y));
        const bounds = { x: left, y: top, w: Math.max(...boxes.map((b) => b.x + b.w)) - left, h: Math.max(...boxes.map((b) => b.y + b.h)) - top };
        const pressed = this.table.boxes.get(pressedId);
        const representative = pressed && moving.has(pressed.id) ? pressed : roots.map((id) => this.table.boxes.get(id)).find((b) => b.kind !== 'overlay');
        const anchor = representative ? gridAnchor(representative, representative.kind === 'node') : gridAnchor(bounds, false);
        const excluded = new Set(moving);
        for (const ancestor of this.table.ancestorsOf(roots)) {
            excluded.add(ancestor);
        }
        const rootBoxes = roots.map((id) => this.table.boxes.get(id));
        const parents = new Set(rootBoxes.map((b) => b.parent ?? null));
        const types = rootBoxes.map((b) => this.schema.types.get(b.type));
        const canReparent = (parents.size === 1) && rootBoxes.every((b, i) => (b.kind !== 'overlay') && b.registered && !types[i]?.stay);
        return {
            bounds,
            anchor,
            excluded,
            lines: this.snapLines(excluded),
            canReparent,
            attachable: (rootBoxes.length === 1) && (boxes.length === 1) && (rootBoxes[0].kind === 'node') && rootBoxes[0].registered && !!types[0]?.attachable && !rootBoxes[0].hiddenBranch,
            parent: canReparent ? [...parents][0] : undefined,
            rootTypes: rootBoxes.map((b) => b.type),
            stays: rootBoxes.filter((b, i) => types[i]?.stay && b.parent).map((b) => ({ box: b, parent: this.table.parentBox(b) })).filter((x) => x.parent && !this.schema.types.get(x.parent.type)?.content),
            lock: axisLock(this.table, this.schema, roots),
            treeLinks: this.treeMovers(roots),
        };
    }

    treeMovers(roots) {
        const chosen = new Set(roots);
        const links = [];
        for (const id of roots) {
            if (this.treeCovered(id, chosen)) {
                continue;
            }
            const link = this.table.treeParent(id);
            if (!link) {
                return null;
            }
            links.push(link);
        }
        return links.length > 0 ? links : null;
    }

    treeCovered(id, chosen) {
        const seen = new Set([id]);
        const stack = [id];
        while (stack.length > 0) {
            const current = stack.pop();
            const parent = this.table.treeParent(current)?.source;
            for (const next of [this.table.boxes.get(current)?.parent, ...(parent ? [parent] : (this.table.carriers.get(current) ?? []))]) {
                if (!next || seen.has(next)) {
                    continue;
                }
                if (chosen.has(next)) {
                    return true;
                }
                seen.add(next);
                stack.push(next);
            }
        }
        return false;
    }

    arrangedRoot(id) {
        const root = this.table.boxes.get(this.table.treeRoot(id));
        return root && (root.kind === 'node') && !root.attachment && this.schema.types.get(root.type)?.treeFlow ? root : null;
    }

    arrangedFlow(id) {
        const flow = this.table.boxes.get(id)?.treeFlow;
        if (flow) {
            return flow;
        }
        const root = this.arrangedRoot(id);
        return root ? this.schema.types.get(root.type).treeFlow : null;
    }

    treeFlow(link) {
        return link.tree && !link.sourceGroup && !link.targetGroup && (this.table.treeParent(link.target)?.id === link.id) ? this.arrangedFlow(link.target) : null;
    }

    treeTargetAt(drag) {
        if (!drag.treeLinks || drag.copy || drag.attach) {
            return null;
        }
        const box = this.boxAt(drag.world, (b) => (b.kind === 'node') && !b.attachment && !drag.moving.has(b.id));
        if (!box || drag.treeLinks.some((link) => link.source === box.id) || !this.arrangedFlow(box.id)) {
            return null;
        }
        return box;
    }

    treeReason(drag, target) {
        for (const link of drag.treeLinks) {
            if (!link.connectable) {
                return 'permission';
            }
            const port = findPort(target, link.sourcePort) ? link.sourcePort : null;
            const reason = checkConnection(this.table, this.schema, { element: target.id, port }, { element: link.target, port: link.targetPort ?? null }, link.type, link.id);
            if (reason) {
                return reason;
            }
        }
        return null;
    }

    updateTreeTarget(drag) {
        const box = this.treeTargetAt(drag);
        if (!box) {
            if (drag.treeTarget) {
                drag.treeTarget = null;
                drag.treeReason = null;
                drag.target = undefined;
                this.clearMarks();
                this.setNotAllowed(false);
                this.hideReason();
                this.layers.preview.replaceChildren();
            }
            return false;
        }
        if (drag.treeTarget !== box.id) {
            drag.treeTarget = box.id;
            drag.treeReason = this.treeReason(drag, box);
            drag.target = undefined;
            drag.nestBlocked = false;
            this.markTarget(drag);
            this.setNotAllowed(Boolean(drag.treeReason));
            if (drag.treeReason) {
                this.showReason(this.reasonText(drag.treeReason), drag.point, true);
            } else {
                this.hideReason();
            }
        }
        this.drawTreeLines(drag, box);
        return true;
    }

    drawTreeLines(drag, target) {
        if (drag.treeReason) {
            this.layers.preview.replaceChildren();
            return;
        }
        const lines = [];
        const flow = this.arrangedFlow(target.id);
        for (const link of drag.treeLinks) {
            const box = this.table.boxes.get(link.target);
            if (box) {
                const moved = { ...box, x: box.x + drag.dx, y: box.y + drag.dy };
                const port = findPort(target, link.sourcePort) ? link.sourcePort : null;
                const points = routeLink({ ...link, source: target.id, sourcePort: port, lane: null, loop: null }, target, moved, this.options.gridSize, flow);
                lines.push(svg('path', { class: 'mussel-diagram-tree-preview', d: toPath(points, link.form, 0, 0, link.radius) }));
            }
        }
        this.layers.preview.replaceChildren(...lines);
    }

    rebaseMove(drag) {
        const basis = drag.roots.every((id) => this.table.boxes.has(id)) ? this.moveBasis(drag.roots, drag.moving, drag.pressed) : null;
        if (!basis) {
            this.cancelDrag(true);
            return;
        }
        Object.assign(drag, basis, { target: undefined, nestBlocked: false, treeTarget: null, treeReason: null });
        this.layers.preview.replaceChildren();
        this.clearMarks();
        this.setNotAllowed(false);
        this.hideReason();
        this.requestFrame();
    }

    linkPaths(saved, element, badges) {
        const labels = [...(element?.querySelectorAll(':scope > .mussel-diagram-link-label') ?? [])].map((group) => ({ group, body: group.querySelector(':scope > .mussel-diagram-link-label-body') }));
        const paths = { hit: element?.querySelector('.mussel-diagram-link-hit'), line: element?.querySelector('.mussel-diagram-link-line'), badges, labels };
        this.save(saved, paths.hit, 'd');
        this.save(saved, paths.line, 'd');
        this.save(saved, paths.badges, 'transform');
        for (const label of labels) {
            this.save(saved, label.group, 'transform');
            this.save(saved, label.body, 'transform');
        }
        return paths;
    }

    badgeSet(id) {
        return this.badgeLayer?.querySelector(`:scope > [data-for="${CSS.escape(id)}"]`) ?? null;
    }

    updateMove(drag) {
        const fixed = moveLock(drag.world.x - drag.startWorld.x, drag.world.y - drag.startWorld.y, drag.copy ? null : drag.lock, drag.shift);
        const locked = fixed.x || fixed.y;
        drag.at = locked ? { x: fixed.x ? drag.startWorld.x : drag.world.x, y: fixed.y ? drag.startWorld.y : drag.world.y } : drag.world;
        let dx = drag.at.x - drag.startWorld.x;
        let dy = drag.at.y - drag.startWorld.y;
        const rect = { x: drag.bounds.x + dx, y: drag.bounds.y + dy, w: drag.bounds.w, h: drag.bounds.h };
        const snapX = fixed.x ? NO_SNAP : this.snapAxisOrGrid(drag.lines.x, [rect.x, rect.x + (rect.w / 2), rect.x + rect.w], drag.anchor.x + dx, drag.alt);
        const snapY = fixed.y ? NO_SNAP : this.snapAxisOrGrid(drag.lines.y, [rect.y, rect.y + (rect.h / 2), rect.y + rect.h], drag.anchor.y + dy, drag.alt);
        dx += snapX.delta;
        dy += snapY.delta;
        ({ dx, dy } = this.clampStays(drag.stays, dx, dy));
        drag.attach = drag.attachable && !drag.copy && !locked ? this.frameNear(drag.world, drag.rootTypes[0], drag.moving, drag.parent) : null;
        if (drag.attach) {
            const box = this.table.boxes.get(drag.roots[0]);
            dx = drag.attach.x - (box.x + (box.w / 2));
            dy = drag.attach.y - (box.y + (box.h / 2));
        }
        drag.dx = dx;
        drag.dy = dy;
        drag.snappedX = !drag.attach && (snapX.line !== null);
        drag.snappedY = !drag.attach && (snapY.line !== null);
        if (drag.live) {
            this.placeMoved(drag);
        }
        this.updateDropTarget(drag);
        this.updateSplit(drag);
        this.drawGuides(drag, { x: drag.bounds.x + dx, y: drag.bounds.y + dy, w: drag.bounds.w, h: drag.bounds.h });
        if (drag.live || !drag.frame) {
            this.drawSelection();
        } else {
            drag.frame.setAttribute('x', drag.bounds.x + dx);
            drag.frame.setAttribute('y', drag.bounds.y + dy);
        }
    }

    clampStays(stays, x, y) {
        let dx = x;
        let dy = y;
        for (const { box, parent } of stays) {
            const padding = this.schema.types.get(parent.type)?.padding ?? [0, 0, 0, 0];
            const minX = parent.x + padding[0] - box.x;
            const maxX = parent.x + parent.w - padding[2] - box.x - box.w;
            const minY = parent.y + padding[1] - box.y;
            const maxY = parent.y + parent.h - padding[3] - box.y - box.h;
            dx = Math.min(Math.max(dx, minX), Math.max(minX, maxX));
            dy = Math.min(Math.max(dy, minY), Math.max(minY, maxY));
        }
        return { dx, dy };
    }

    updateSplit(drag) {
        const root = drag.roots.length === 1 ? this.table.boxes.get(drag.roots[0]) : null;
        const rect = this.root.getBoundingClientRect();
        const point = drag.at === drag.world ? drag.point : { x: (drag.at.x * this.view.zoom) + this.view.x, y: (drag.at.y * this.view.zoom) + this.view.y };
        const client = point ? { x: point.x + rect.left, y: point.y + rect.top } : null;
        const split = !drag.copy && !drag.attach && !drag.treeTarget && !drag.nestBlocked && (root?.kind === 'node') && (drag.links.size === 0) && !root.hiddenLinks && !drag.alt && client
            ? this.spliceAt(client, { ...root, x: root.x + drag.dx, y: root.y + drag.dy, parent: drag.canReparent && (drag.target !== undefined) ? drag.target : root.parent }, root.id)
            : null;
        this.markSplit(drag, split);
    }

    markSplit(state, split) {
        if (state.split?.linkId === split?.linkId) {
            return;
        }
        state.split?.element?.removeAttribute('data-split-target');
        state.split = split;
        split?.element?.setAttribute('data-split-target', '');
    }

    updateDropTarget(drag) {
        if (this.updateTreeTarget(drag)) {
            return;
        }
        if (drag.attach) {
            if (drag.nestBlocked) {
                drag.nestBlocked = false;
                this.setNotAllowed(false);
                this.hideReason();
            }
            if (drag.target !== drag.attach.group) {
                drag.target = drag.attach.group;
                this.markTarget(drag);
            }
            drag.attachMarked = true;
            return;
        }
        if (drag.attachMarked) {
            drag.attachMarked = false;
            drag.target = undefined;
            this.clearMarks();
        }
        if (!drag.canReparent) {
            drag.target = undefined;
            return;
        }
        const group = this.boxAt(drag.at, (box) => (box.kind === 'group') && !drag.moving.has(box.id) && drag.rootTypes.every((type) => canNest(this.schema, type, box)));
        const root = this.table.root;
        const into = group ?? root;
        const outer = root?.id ?? null;
        const full = Boolean(into) && (drag.copy || (into.id !== drag.parent)) && !canHold(this.schema, this.table, into, drag.rootTypes.length);
        const target = full ? drag.parent : (into?.id ?? null);
        const blocked = full || ((target === outer) && (drag.parent !== outer) && !drag.rootTypes.every((type) => canNest(this.schema, type, root)));
        if (blocked !== !!drag.nestBlocked) {
            drag.nestBlocked = blocked;
            this.setNotAllowed(blocked);
            if (blocked) {
                this.showReason(this.reasonText('nesting'), drag.point, true);
            } else {
                this.hideReason();
            }
        }
        if (target === drag.target) {
            return;
        }
        drag.target = target;
        this.markTarget(drag);
    }

    markTarget(drag) {
        this.clearMarks();
        const target = drag.treeTarget ?? drag.target ?? null;
        if ((target !== null) && (drag.treeTarget || drag.attach || (target !== drag.parent))) {
            this.mark(this.element(target), drag.treeTarget && drag.treeReason ? 'data-not-allowed' : 'data-drop-target');
        }
    }

    frameNear(point, typeName, excluded, parent) {
        const reach = ATTACH_DISTANCE / this.view.zoom;
        let best = null;
        for (const box of this.table.boxes.values()) {
            if ((box.kind !== 'group') || excluded?.has(box.id) || !canNest(this.schema, typeName, box) || ((box.id !== parent) && !canHold(this.schema, this.table, box, 1))) {
                continue;
            }
            const near = nearestOnFrame(box, point);
            if ((near.distance <= reach) && (!best || (near.distance < best.distance))) {
                best = { ...near, group: box.id };
            }
        }
        return best;
    }

    movedBox(drag, id) {
        const box = this.table.boxes.get(id);
        return box && drag.moving.has(id) ? { ...box, x: box.x + drag.dx, y: box.y + drag.dy } : box;
    }

    placeMoved(drag) {
        for (const [id, element] of drag.elements) {
            const box = this.table.boxes.get(id);
            if (box) {
                writeAttribute(drag.written, element, 'transform', `translate(${formatNumber(box.x + drag.dx)},${formatNumber(box.y + drag.dy)})`, drag.saved);
            }
        }
        for (const [id, set] of drag.badgeSets) {
            const box = this.table.boxes.get(id);
            if (box) {
                writeAttribute(drag.written, set, 'transform', `translate(${formatNumber(box.x + drag.dx)},${formatNumber(box.y + drag.dy)})`, drag.saved);
            }
        }
        for (const link of drag.links) {
            this.drawLink(link, this.movedBox(drag, drawnSource(link)), this.movedBox(drag, drawnTarget(link)), drag.paths.get(link.id), drag.written, drag.saved);
        }
    }

    drawLink(drawn, source, target, paths, written, saved) {
        if (!source || !target || !paths) {
            return;
        }
        const own = this.table.links.get(drawn.id) ?? drawn;
        const ports = own.switches ? nearestPorts(this.table, this.schema, own, source, target) : null;
        const link = ports ? { ...own, ...ports, lane: null } : own;
        this.drawRoute(link, this.carried(link, source, target) ?? this.automaticRoute(link, source, target), paths, written, saved);
    }

    automaticRoute(link, source, target) {
        return routeLink(link, source, target, this.options.gridSize, this.treeFlow(link));
    }

    carried(link, source, target, [sourcePort, targetPort] = shownPorts(link, source, target)) {
        const formerOf = (box, id) => (box.id === id ? this.table.boxes.get(id) : null);
        return link.route
            ? fitRoute(pointsFrom(link.route), { box: source, port: sourcePort, former: formerOf(source, drawnSource(link)) }, { box: target, port: targetPort, former: formerOf(target, drawnTarget(link)) }, link.form)
            : null;
    }

    carryRoutes(links, boxOf) {
        const previous = new Map();
        for (const { id } of links) {
            const link = this.table.links.get(id);
            const [source, target] = link?.route ? [boxOf(drawnSource(link)), boxOf(drawnTarget(link))] : [];
            if (source && target) {
                const points = this.carried(link, source, target);
                previous.set(id, link);
                this.table.links.set(id, { ...link, route: points && flatten(points) });
            }
        }
        return previous;
    }

    drawRoute(link, points, paths, written, saved) {
        if (paths.hit) {
            writeAttribute(written, paths.hit, 'd', toPath(points, link.form, 0, 0, link.radius), saved);
        }
        if (paths.line) {
            writeAttribute(written, paths.line, 'd', toPath(points, link.form, link.sourceCut, link.targetCut, link.radius), saved);
        }
        if (!paths.badges && !(paths.labels?.length > 0)) {
            return;
        }
        const line = linePoints(points, link.form);
        if (paths.badges) {
            const middle = pointAlong(line, 'middle', 0);
            writeAttribute(written, paths.badges, 'transform', `translate(${formatNumber(middle.x)},${formatNumber(middle.y)})`, saved);
        }
        if (paths.labels?.length > 0) {
            for (const { group, body } of paths.labels) {
                const placement = group.getAttribute('data-placement') ?? 'middle';
                const moved = group.hasAttribute('data-offset');
                const at = moved ? movedPoint(line, group) : pointAlong(line, placement, Number(group.getAttribute('data-distance')) || 0);
                writeAttribute(written, group, 'transform', `translate(${formatNumber(at.x)},${formatNumber(at.y)})`, saved);
                if (body && group.musselBox && !moved) {
                    writeAttribute(written, body, 'transform', linkLabelTransform(linkLabelOffset(placement, group.getAttribute('data-side'), at.tx, at.ty, group.musselBox.w, group.musselBox.h)), saved);
                }
            }
        }
    }

    finishMove(drag) {
        const splitLinkId = drag.split?.linkId ?? null;
        this.markSplit(drag, null);
        this.layers.preview.replaceChildren();
        if (drag.copy) {
            this.finishCopy(drag);
            return;
        }
        if ((drag.dx === 0) && (drag.dy === 0)) {
            this.restoreDrag(drag);
            return;
        }
        if (drag.nestBlocked) {
            this.restoreDrag(drag);
            this.showReason(this.reasonText('nesting'), drag.point);
            return;
        }
        if (drag.treeTarget && drag.treeReason) {
            this.restoreDrag(drag);
            this.showReason(this.reasonText(drag.treeReason), drag.point);
            return;
        }
        const treeTarget = drag.treeTarget ?? null;
        const reparent = drag.canReparent && (drag.target !== undefined) && (drag.target !== drag.parent);
        const parentId = reparent ? drag.target : null;
        const attach = drag.attach;
        const call = (number) => this.dotnet.invokeMethodAsync('CommitMoveAsync', drag.roots, drag.dx, drag.dy, reparent, parentId, splitLinkId, drag.startVersion, this.rejections, this.selectionArgument(), number, attach?.side ?? null, attach?.ratio ?? 0, treeTarget);
        if ((treeTarget !== null) || drag.roots.some((id) => this.table.boxes.has(id) && this.arranged(this.table.boxes.get(id)))) {
            this.restoreDrag(drag);
            this.commit(drag, { saved: new Map(), previous: new Map() }, call);
            return;
        }
        this.placeMoved(drag);
        const previousLinks = this.carryRoutes(drag.links, (id) => this.movedBox(drag, id));
        const previous = new Map();
        for (const id of drag.moving) {
            const box = this.table.boxes.get(id);
            if (box) {
                previous.set(id, box);
                const root = drag.roots.includes(id);
                const parent = reparent && root ? parentId : box.parent;
                const attachment = root && drag.attachable ? (attach ? { side: attach.side, ratio: attach.ratio } : null) : box.attachment;
                this.table.boxes.set(id, { ...shiftBox(box, drag.dx, drag.dy), parent, attachment });
            }
        }
        if (reparent || (previousLinks.size > 0)) {
            this.table.index();
        }
        this.commit(drag, { saved: drag.saved, previous, previousLinks, moved: drag.moved }, call);
    }

    finishCopy(drag) {
        if ((drag.dx === 0) && (drag.dy === 0)) {
            return;
        }
        if (drag.nestBlocked) {
            this.showReason(this.reasonText('nesting'), drag.point);
            return;
        }
        const reparent = drag.canReparent && (drag.target !== undefined) && (drag.target !== drag.parent);
        const parentId = reparent ? drag.target : null;
        const frame = svg('rect', { class: 'mussel-diagram-place-frame', x: drag.bounds.x + drag.dx, y: drag.bounds.y + drag.dy, width: drag.bounds.w, height: drag.bounds.h });
        this.layers.pending.append(frame);
        this.commit(drag, { saved: new Map(), previous: new Map(), overlays: [frame] }, (number) => this.dotnet.invokeMethodAsync('CommitDuplicateAsync', drag.roots, drag.dx, drag.dy, reparent, parentId, drag.startVersion, this.rejections, this.selectionArgument(), number));
    }

    keyMoveRoots() {
        const movable = [...this.selection].filter((id) => {
            const box = this.table.boxes.get(id);
            return box?.movable && !this.arranged(box);
        });
        const outermost = this.table.outermost(movable, new Set(movable));
        return outermost.length > 1 ? outermost.filter((id) => !this.table.boxes.get(id)?.attachment) : outermost;
    }

    arranged(box) {
        const parent = this.table.parentBox(box);
        return Boolean(parent && this.schema.types.get(parent.type)?.arranged) || Boolean(box.treeFlow) || (Boolean(this.table.treeParent(box.id)) && Boolean(this.arrangedRoot(box.id)));
    }

    keyMoveAllowed(roots, move) {
        if (roots.length === 0) {
            return false;
        }
        const root = roots.length === 1 ? this.table.boxes.get(roots[0]) : null;
        if (root?.attachment) {
            return ((root.attachment.side === 'top') || (root.attachment.side === 'bottom')) === (move.x !== 0);
        }
        const lock = axisLock(this.table, this.schema, roots);
        return move.x !== 0 ? !lock.x : !lock.y;
    }

    keyCommand(name) {
        const move = KEY_MOVES.get(name);
        if (!move || !this.options.moveEnabled || this.waiting || this.drag || this.press || this.pan || this.pinch || this.external || this.editor || this.picker) {
            return false;
        }
        const roots = this.nudge?.roots ?? this.keyMoveRoots();
        if (!this.keyMoveAllowed(roots, move) || (!this.nudge && !this.startNudge(roots))) {
            return false;
        }
        this.stepNudge(move);
        return true;
    }

    startNudge(roots) {
        const moving = this.table.movingSet(roots);
        const first = [...this.selection].find((id) => moving.has(id) && (this.table.boxes.get(id)?.kind !== 'overlay'));
        const basis = this.moveBasis(roots, moving, first);
        if (!basis) {
            return false;
        }
        this.clearHover();
        const live = moving.size <= this.options.livePreviewLimit;
        this.nudge = {
            kind: 'move',
            copy: false,
            roots,
            moving,
            live,
            moved: live ? roots : [],
            links: this.table.linksOf(moving),
            first,
            ...basis,
            dx: 0,
            dy: 0,
            alt: false,
            snappedX: true,
            snappedY: true,
            attach: null,
            saved: new Map(),
            written: new Map(),
            startVersion: this.table.version,
            elements: new Map(),
            badgeSets: new Map(),
            paths: new Map(),
            timer: 0,
        };
        this.nudge.shown = elementBounds(this.table, [...this.selection].filter((id) => moving.has(id))) ?? { x: basis.bounds.x, y: basis.bounds.y, width: basis.bounds.w, height: basis.bounds.h };
        this.watchDrawn(this.nudge);
        this.takeMoved(this.nudge);
        return true;
    }

    stepNudge(move) {
        const nudge = this.nudge;
        clearTimeout(nudge.timer);
        const before = { ...nudge.shown, x: nudge.shown.x + nudge.dx, y: nudge.shown.y + nudge.dy };
        const grid = this.options.snapToGrid && (this.options.gridSize > 0) ? this.options.gridSize : 0;
        const root = nudge.roots.length === 1 ? this.table.boxes.get(nudge.roots[0]) : null;
        const frame = root?.attachment ? this.table.boxes.get(root.parent) : null;
        if (frame) {
            const center = { x: root.x + (root.w / 2), y: root.y + (root.h / 2) };
            const along = move.x !== 0;
            const value = along ? center.x + nudge.dx : center.y + nudge.dy;
            const next = value + keyStep(value, along ? move.x : move.y, move.size, grid);
            const length = along ? frame.w : frame.h;
            const ratio = length > 0 ? Math.min(Math.max((next - (along ? frame.x : frame.y)) / length, 0), 1) : 0.5;
            const point = attachmentPoint(frame, root.attachment.side, ratio);
            nudge.attach = { side: root.attachment.side, ratio };
            nudge.dx = point.x - center.x;
            nudge.dy = point.y - center.y;
            nudge.alt = true;
        } else {
            const pixel = move.size === 'pixel';
            const dx = nudge.dx + (move.x !== 0 ? keyStep(nudge.anchor.x + nudge.dx, move.x, move.size, grid) : 0);
            const dy = nudge.dy + (move.y !== 0 ? keyStep(nudge.anchor.y + nudge.dy, move.y, move.size, grid) : 0);
            Object.assign(nudge, this.clampStays(nudge.stays, dx, dy));
            nudge.alt = pixel;
            if (!pixel) {
                nudge.lines = this.snapLines(nudge.excluded);
            }
        }
        this.showNudge(nudge);
        this.arrive();
        this.shiftView(followShift(this.view, this.size.width, this.size.height, before, { ...nudge.shown, x: nudge.shown.x + nudge.dx, y: nudge.shown.y + nudge.dy }, REVEAL_MARGIN));
        nudge.timer = setTimeout(() => this.flushNudge(), KEY_MOVE_DELAY);
    }

    showNudge(nudge) {
        if (nudge.live) {
            this.placeMoved(nudge);
        }
        this.drawGuides(nudge, { x: nudge.bounds.x + nudge.dx, y: nudge.bounds.y + nudge.dy, w: nudge.bounds.w, h: nudge.bounds.h });
        this.drawSelection();
    }

    flushNudge() {
        const nudge = this.nudge;
        if (!nudge) {
            return;
        }
        clearTimeout(nudge.timer);
        nudge.watcher.disconnect();
        this.nudge = null;
        this.layers.guides.replaceChildren();
        if ((nudge.dx === 0) && (nudge.dy === 0)) {
            restore(nudge.saved, nudge.written);
            this.settlePending();
            this.drawSelection();
            return;
        }
        this.placeMoved(nudge);
        const previousLinks = this.carryRoutes(nudge.links, (id) => this.movedBox(nudge, id));
        const previous = new Map();
        for (const id of nudge.moving) {
            const box = this.table.boxes.get(id);
            if (box) {
                previous.set(id, box);
                const attachment = nudge.attach && (id === nudge.roots[0]) ? nudge.attach : box.attachment;
                this.table.boxes.set(id, { ...shiftBox(box, nudge.dx, nudge.dy), attachment });
            }
        }
        if (previousLinks.size > 0) {
            this.table.index();
        }
        const { roots, dx, dy, bounds, attach, startVersion } = nudge;
        const point = { x: ((bounds.x + dx + (bounds.w / 2)) * this.view.zoom) + this.view.x, y: ((bounds.y + dy + (bounds.h / 2)) * this.view.zoom) + this.view.y };
        this.commit({ point }, { saved: nudge.saved, previous, previousLinks, moved: nudge.moved }, (number) => this.dotnet.invokeMethodAsync('CommitMoveAsync', roots, dx, dy, false, null, null, startVersion, this.rejections, this.selectionArgument(), number, attach?.side ?? null, attach?.ratio ?? 0, null));
        this.drawSelection();
    }

    cancelNudge() {
        const nudge = this.nudge;
        if (!nudge) {
            return;
        }
        clearTimeout(nudge.timer);
        nudge.watcher.disconnect();
        this.nudge = null;
        restore(nudge.saved, nudge.written);
        this.settlePending();
        this.layers.guides.replaceChildren();
        this.drawSelection();
    }

    rebaseNudge() {
        const nudge = this.nudge;
        const basis = nudge.roots.every((id) => this.table.boxes.has(id)) ? this.moveBasis(nudge.roots, nudge.moving, nudge.first) : null;
        if (!basis) {
            this.cancelNudge();
            return;
        }
        Object.assign(nudge, basis);
        this.showNudge(nudge);
    }

    startResize(press) {
        const box = this.table.boxes.get(press.hit.id);
        if (!box?.resizable || !this.options.resizeEnabled) {
            return false;
        }
        const attached = (this.table.children.get(box.id) ?? []).filter((id) => this.table.boxes.get(id)?.attachment);
        const held = [box.id, ...attached];
        this.beginDrag({
            kind: 'resize',
            id: box.id,
            ...this.resizeBasis(box),
            handle: press.hit.handle,
            moving: new Set(attached),
            held,
            links: this.table.linksOf(held),
            placed: new Map(),
            elements: new Map(),
            badgeSets: new Map(),
            paths: new Map(),
            saved: new Map(),
            written: new Map(),
            startWorld: press.world,
            rect: { x: box.x, y: box.y, w: box.w, h: box.h },
            startVersion: this.table.version,
        });
        this.takeMoved(this.drag);
        return true;
    }

    resizeBasis(box) {
        const type = this.schema.types.get(box.type);
        const excluded = new Set([box.id, ...this.table.ancestors(box.id), ...this.table.descendants(box.id)]);
        return {
            box,
            limits: {
                ...sizeLimits(type),
                inner: box.kind === 'group' ? this.table.innerBounds(box.id, type?.padding) : null,
            },
            lines: this.snapLines(excluded),
        };
    }

    rebaseResize(drag) {
        const box = this.table.boxes.get(drag.id);
        if (!box) {
            this.cancelDrag(true);
            return;
        }
        Object.assign(drag, this.resizeBasis(box));
        this.requestFrame();
    }

    updateResize(drag) {
        const dx = drag.world.x - drag.startWorld.x;
        const dy = drag.world.y - drag.startWorld.y;
        const edges = resizeEdges(drag.box, drag.handle, dx, dy);
        const driving = drag.shift ? aspectAxis(drag.box, drag.handle, edges) : null;
        drag.snappedX = false;
        drag.snappedY = false;
        const snapEdge = (lines, value) => this.snapAxisOrGrid(lines, [value], value, drag.alt);
        for (const [name, axis] of [['left', 'x'], ['right', 'x'], ['top', 'y'], ['bottom', 'y']]) {
            const moving = { left: 'w', right: 'e', top: 'n', bottom: 's' }[name];
            if (!drag.handle.includes(moving) || (driving && (axis !== driving))) {
                continue;
            }
            const snap = snapEdge(drag.lines[axis], edges[name]);
            edges[name] += snap.delta;
            if (snap.line !== null) {
                drag[axis === 'x' ? 'snappedX' : 'snappedY'] = true;
            }
        }
        drag.rect = driving ? aspectResize(drag.box, drag.handle, edges, drag.limits, driving) : limitResize(edges, drag.handle, drag.limits);
        const placed = new Map([[drag.id, { ...drag.box, ...drag.rect }]]);
        for (const id of drag.moving) {
            const child = this.table.boxes.get(id);
            if (!child?.attachment) {
                continue;
            }
            const point = attachmentPoint(drag.rect, child.attachment.side, child.attachment.ratio);
            const moved = { ...child, x: point.x - (child.w / 2), y: point.y - (child.h / 2) };
            placed.set(id, moved);
            for (const target of [drag.elements.get(id), drag.badgeSets.get(id)]) {
                if (target) {
                    writeAttribute(drag.written, target, 'transform', `translate(${formatNumber(moved.x)},${formatNumber(moved.y)})`, drag.saved);
                }
            }
        }
        drag.placed = placed;
        const boxOf = (id) => placed.get(id) ?? this.table.boxes.get(id);
        for (const link of drag.links) {
            this.drawLink(link, boxOf(drawnSource(link)), boxOf(drawnTarget(link)), drag.paths.get(link.id), drag.written, drag.saved);
        }
        this.drawGuides(drag, drag.rect);
        this.layers.preview.replaceChildren(svg('rect', { class: 'mussel-diagram-resize-frame', x: drag.rect.x, y: drag.rect.y, width: drag.rect.w, height: drag.rect.h }));
    }

    startLabelMove(press) {
        const link = this.table.links.get(press.hit.id);
        const group = press.hit.label;
        const body = group.querySelector(':scope > .mussel-diagram-link-label-body');
        if (!this.options.moveEnabled || !link?.movable || !body) {
            return false;
        }
        const points = this.labelLine(link.id);
        if (!points) {
            return false;
        }
        if (!this.selection.has(link.id) && this.options.selectionEnabled && link.selectable) {
            this.setSelection([link.id]);
        }
        const at = translateOf(group.getAttribute('transform'));
        const offset = translateOf(body.getAttribute('transform'));
        this.beginDrag({
            kind: 'label',
            link: link.id,
            held: [link.id],
            group,
            body,
            points,
            placement: group.getAttribute('data-placement') ?? 'middle',
            slots: [...body.querySelectorAll(':scope > .mussel-diagram-label')].map((text) => text.getAttribute('data-slot')),
            center: { x: at.x + offset.x, y: at.y + offset.y },
            startWorld: press.world,
            position: null,
            saved: new Map(),
            written: new Map(),
            startVersion: this.table.version,
        });
        this.save(this.drag.saved, group, 'transform');
        this.save(this.drag.saved, body, 'transform');
        return true;
    }

    labelLine(id) {
        const hit = this.element(id)?.querySelector(':scope > .mussel-diagram-link-hit');
        const points = hit ? linePoints(routePoints(hit.getAttribute('d')), this.table.links.get(id)?.form) : [];
        return points.length < 2 ? null : points;
    }

    updateLabelMove(drag) {
        const x = drag.center.x + (drag.world.x - drag.startWorld.x);
        const y = drag.center.y + (drag.world.y - drag.startWorld.y);
        const near = nearestAlong(drag.points, x, y);
        drag.position = { along: labelAlong(drag.placement, near.distance, near.total), x: Math.round((x - near.x) * 100) / 100, y: Math.round((y - near.y) * 100) / 100 };
        const blocked = Boolean(this.boxAt({ x, y }, (box) => box.kind === 'node'));
        if (blocked !== Boolean(drag.blocked)) {
            drag.blocked = blocked;
            this.setNotAllowed(blocked);
            if (blocked) {
                this.showReason(this.reasonText('nesting'), drag.point, true);
            } else {
                this.hideReason();
            }
        }
        writeAttribute(drag.written, drag.group, 'transform', `translate(${formatNumber(near.x)},${formatNumber(near.y)})`, drag.saved);
        writeAttribute(drag.written, drag.body, 'transform', linkLabelTransform(drag.position), drag.saved);
    }

    finishLabelMove(drag) {
        if (!drag.position || ((drag.world.x === drag.startWorld.x) && (drag.world.y === drag.startWorld.y))) {
            this.restoreDrag(drag);
            return;
        }
        if (drag.blocked) {
            this.restoreDrag(drag);
            this.showReason(this.reasonText('nesting'), drag.point);
            return;
        }
        const { along, x, y } = drag.position;
        this.commit(drag, { saved: drag.saved, previous: new Map(), held: drag.held }, (number) => this.dotnet.invokeMethodAsync('CommitLabelMoveAsync', drag.link, drag.slots, along, x, y, drag.startVersion, this.rejections, this.selectionArgument(), number));
    }

    startRoute(press) {
        const { id, route } = press.hit;
        const drag = this.routeDrag(id, route);
        if (!drag) {
            return false;
        }
        drag.startWorld = press.world;
        drag.start = route.part === 'add' ? press.world : drag.points[route.index];
        this.beginDrag(drag);
        this.drawHandles();
        return true;
    }

    routeDrag(id, { part, index }) {
        const route = this.editableRoute();
        const segment = (route?.link.id === id) && (part === 'segment') ? segmentsOfRoute(route.points)[index] : null;
        if ((route?.link.id !== id) || ((part === 'segment') && !segment)) {
            return null;
        }
        const saved = new Map();
        return {
            ...route,
            kind: 'route',
            part,
            index,
            segment,
            route: undefined,
            paths: this.linkPaths(saved, route.element, this.badgeSet(id)),
            saved,
            written: new Map(),
            startVersion: this.table.version,
        };
    }

    updateRoute(drag) {
        const { link, points, index, source, target } = drag;
        const dx = drag.world.x - drag.startWorld.x;
        const dy = drag.world.y - drag.startWorld.y;
        if (drag.segment) {
            const at = this.snapSegment(drag, drag.segment.at + (drag.segment.horizontal ? dy : dx));
            drag.route = moveSegment(points, index, at, source, target, link.stub) ?? drag.route;
        } else {
            drag.route = moveBend(points, index, drag.part === 'add', this.snapBend(drag, { x: drag.start.x + dx, y: drag.start.y + dy }), source, target);
        }
        if (drag.route !== undefined) {
            this.drawRoute(link, drag.route ?? this.automaticRoute(link, source.box, target.box), drag.paths, drag.written, drag.saved);
        }
    }

    snapSegment(drag, value) {
        if (drag.alt) {
            return roundPlace(value);
        }
        const { points, index, segment, source, target } = drag;
        const lines = segmentsOfRoute(points);
        const isTied = ((index === 0) && source.port) || ((index === lines.length - 1) && target.port);
        const near = snapValue([lines[index - 2]?.at, lines[index + 2]?.at, isTied ? segment.at : undefined], value, ROUTE_TOLERANCE / this.view.zoom);
        if (near !== null) {
            return near;
        }
        const ends = [source, target].map(({ box, port }) => referenceOf(box, port)).map((at) => (segment.horizontal ? at.y : at.x));
        return this.snapPlace(ends, value);
    }

    snapBend(drag, at) {
        const beside = besideBend(drag.points, drag.index, drag.part === 'add', drag.source, drag.target);
        const tolerance = this.options.snapTolerance / this.view.zoom;
        if (drag.alt) {
            return drag.shift ? angledBend(beside, at, tolerance, (value) => value) : roundPoint(at);
        }
        const snapped = drag.shift ? angledBend(beside, at, tolerance, (value) => this.gridPlace(value)) : { x: this.snapPlace(beside.map((point) => point.x), at.x), y: this.snapPlace(beside.map((point) => point.y), at.y) };
        return [at, snapped].some((point) => distanceBetween(nearestAlong(beside, point.x, point.y), point) <= ROUTE_TOLERANCE / this.view.zoom) ? null : snapped;
    }

    snapPlace(values, value) {
        const near = this.options.snapToElements ? snapValue(values, value, this.options.snapTolerance / this.view.zoom) : null;
        return near ?? this.gridPlace(value);
    }

    gridPlace(value) {
        return this.options.snapToGrid ? gridSnap(value, this.options.gridSize) : roundPlace(value);
    }

    finishRoute(drag) {
        const { link, points } = drag;
        const route = drag.route ?? null;
        if ((drag.route === undefined) || (route ? sameRoute(route, points) : !link.route)) {
            this.restoreDrag(drag);
            return;
        }
        const previousLinks = applyEntry(this.table.links, link.id, { route: route && flatten(route), lane: null, loop: null });
        if (previousLinks === null) {
            this.restoreDrag(drag);
            return;
        }
        this.table.index();
        this.commit(drag, { saved: drag.saved, previous: new Map(), previousLinks }, (number) => this.dotnet.invokeMethodAsync('CommitRouteAsync', link.id, route ? flatten(route) : [], drag.startVersion, this.rejections, this.selectionArgument(), number));
    }

    removeBend(hit, point) {
        const drag = this.waiting ? null : this.routeDrag(hit.id, hit.route);
        if (!drag) {
            return;
        }
        const { link, source, target } = drag;
        drag.point = point;
        drag.route = moveBend(drag.points, drag.index, false, null, source, target);
        this.drawRoute(link, drag.route ?? this.automaticRoute(link, source.box, target.box), drag.paths, drag.written, drag.saved);
        this.finishRoute(drag);
        this.drawSelection();
    }

    routeLost({ link, source, target }) {
        const current = this.table.links.get(link.id);
        const isMoved = ({ box }) => {
            const now = this.table.boxes.get(box.id);
            return !now || (now.x !== box.x) || (now.y !== box.y) || (now.w !== box.w) || (now.h !== box.h);
        };
        return !current || ['source', 'sourcePort', 'sourceGroup', 'target', 'targetPort', 'targetGroup', 'form'].some((name) => (current[name] ?? null) !== (link[name] ?? null)) ||
            !sameRoute(pointsFrom(current.route), pointsFrom(link.route)) || isMoved(source) || isMoved(target);
    }

    finishResize(drag) {
        const { rect, box } = drag;
        this.layers.preview.replaceChildren();
        if ((rect.x === box.x) && (rect.y === box.y) && (rect.w === box.w) && (rect.h === box.h)) {
            this.restoreDrag(drag);
            return;
        }
        const previousLinks = this.carryRoutes(drag.links, (id) => drag.placed.get(id) ?? this.table.boxes.get(id));
        const previous = applyEntry(this.table.boxes, box.id, rect);
        if (previous === null) {
            this.restoreDrag(drag);
            return;
        }
        for (const [id, moved] of drag.placed) {
            const current = this.table.boxes.get(id);
            if ((id !== box.id) && current) {
                previous.set(id, current);
                this.table.boxes.set(id, { ...current, x: moved.x, y: moved.y });
            }
        }
        const attached = new Set([...drag.elements.values(), ...drag.badgeSets.values()]);
        const routes = new Map([...drag.saved].filter(([element]) => !attached.has(element)));
        for (const element of routes.keys()) {
            drag.saved.delete(element);
        }
        restore(routes, drag.written);
        const frame = svg('rect', { class: 'mussel-diagram-resize-frame', x: rect.x, y: rect.y, width: rect.w, height: rect.h });
        this.layers.pending.append(frame);
        const left = rect.x - box.x;
        const top = rect.y - box.y;
        if (previousLinks.size > 0) {
            this.table.index();
        }
        this.commit(drag, { saved: drag.saved, previous, previousLinks, overlays: [frame], held: drag.held }, (number) => this.dotnet.invokeMethodAsync('CommitResizeAsync', box.id, left, top, left + (rect.w - box.w), top + (rect.h - box.h), drag.startVersion, this.rejections, this.selectionArgument(), number));
    }

    targetArea() {
        const { x, y, w, h } = this.visibleArea();
        const margin = Math.max(w, h) / 2;
        return { x: x - margin, y: y - margin, w: w + (margin * 2), h: h + (margin * 2) };
    }

    connectionTargets(drag) {
        const { area, check } = drag;
        const start = drag === this.linking ? drag.from.element : null;
        const targets = [];
        for (const box of this.table.boxes.values()) {
            if (!box.registered || (box.id === start) || (box.x + box.w < area.x) || (box.x > area.x + area.w) || (box.y + box.h < area.y) || (box.y > area.y + area.h)) {
                continue;
            }
            for (const port of box.ports ?? []) {
                if (!check({ element: box.id, port: port.id })) {
                    targets.push({ box, port });
                }
            }
            if (box.whole && !check({ element: box.id, port: null })) {
                targets.push({ box, port: null });
            }
        }
        return targets;
    }

    followTargets(drag) {
        if (!drag.area || !covers(drag.area, this.visibleArea())) {
            drag.area = this.targetArea();
            drag.targets = this.connectionTargets(drag);
            drag.zoom = null;
            this.revealPorts(drag);
        }
        if (drag.zoom !== this.view.zoom) {
            drag.zoom = this.view.zoom;
            this.drawCandidates(drag);
        }
    }

    linkTypeFor(from) {
        const port = findPort(this.table.boxes.get(from.element), from.port);
        return (port?.direction === 'in' ? null : port?.linkType) ?? this.options.linkType ?? this.schema.defaultLinkType;
    }

    checkLink(from, end, linkType) {
        const link = linkBetween(this.table, from, end, linkType);
        return checkConnection(this.table, this.schema, link.source, link.target, link.linkType, null);
    }

    startOf(press) {
        const { id, port } = press.hit;
        const box = this.table.boxes.get(id);
        return { element: id, port: port ?? (box?.whole ? null : this.nearestStartPort(box, press.world)?.id) ?? null };
    }

    startConnectFrom(press) {
        const started = this.startConnect(press, this.startOf(press), null);
        press.consumed = !started;
        return started;
    }

    nearestStartPort(box, point) {
        let nearest = null;
        let distance = Infinity;
        for (const port of box?.ports ?? []) {
            if ((port.direction === 'in') || (((port.max ?? null) !== null) && (linksAt(this.table, box.id, port.id, null) >= port.max))) {
                continue;
            }
            const at = pointOfPort(box, port);
            const away = Math.hypot(at.x - point.x, at.y - point.y);
            if (away < distance) {
                nearest = port;
                distance = away;
            }
        }
        return nearest;
    }

    connection(from, side) {
        const box = this.table.boxes.get(from.element);
        if (!this.options.connectEnabled || !box?.connectable || (from.port ? !findPort(box, from.port) : !box.whole)) {
            return null;
        }
        const linkType = this.linkTypeFor(from);
        return { kind: 'connect', from, side, linkType, check: (end) => this.checkLink(from, end, linkType), target: null };
    }

    startConnect(press, from, side) {
        const drag = this.connection(from, side);
        if (!drag) {
            return false;
        }
        drag.startWorld = press.world;
        this.beginDrag(drag);
        this.root.classList.add('mussel-diagram-connecting');
        this.followTargets(drag);
        return true;
    }

    startLinking(press) {
        this.clearHover();
        this.linking = { from: this.startOf(press), area: null, point: null };
        this.watchDrawn(this.linking);
        this.root.classList.add('mussel-diagram-linking');
        this.renderLinking();
        this.placeSelectionBar();
    }

    aimLinking(event) {
        if (this.linking) {
            this.linking.point = this.lastPointer;
            this.linking.client = { clientX: event.clientX, clientY: event.clientY };
            this.requestFrame();
        }
    }

    refreshDrag() {
        const drag = this.drag ?? this.linking;
        if (drag) {
            drag.area = null;
            this.requestFrame();
        }
        this.refreshPlacing();
    }

    refreshPlacing() {
        if (this.placing) {
            this.placing.lines = null;
            this.requestFrame();
        }
    }

    renderLinking() {
        const linking = this.linking;
        if (!linking) {
            return;
        }
        if (!linking.area) {
            const connection = this.connection(linking.from, null);
            if (!connection) {
                this.endLinking();
                return;
            }
            Object.assign(linking, connection);
        }
        this.followTargets(linking);
        if (!linking.point) {
            if (linking.aimed) {
                linking.aimed = false;
                this.clearConnection();
            }
            return;
        }
        linking.aimed = true;
        linking.world = this.toWorld(linking.point);
        linking.under = this.hitBoxAt(linking.world, null, true) ?? this.boxUnder(linking.client);
        if (linking.under?.id === linking.from.element) {
            linking.target = null;
            linking.rejection = null;
            this.clearConnection();
        } else {
            this.updateConnect(linking);
        }
    }

    boxUnder({ clientX, clientY }) {
        const target = document.elementFromPoint(clientX, clientY);
        const hit = target ? this.hit({ target }) : null;
        return (hit?.kind === 'element') && hit.box ? this.table.boxes.get(hit.id) : null;
    }

    clickLinking(press) {
        const linking = this.linking;
        linking.point = press.point;
        linking.client = { clientX: press.x, clientY: press.y };
        linking.touch = press.touch;
        this.renderLinking();
        if (this.linking !== linking) {
            return;
        }
        if (linking.under?.id === linking.from.element) {
            this.endLinking();
            return;
        }
        if (linking.target && !this.waiting) {
            this.endLinking();
            this.finishConnect(linking);
            return;
        }
        if (!linking.target && !linking.rejection && !linking.under) {
            this.openPicker(linking.from, { kind: 'point', point: linking.world }, linking.point);
        }
        if (press.touch && this.linking) {
            linking.point = null;
            linking.aimed = false;
            this.clearConnection();
        }
        if (linking.rejection) {
            this.showReason(this.reasonText(linking.rejection.reason), press.point);
        }
    }

    endLinking() {
        const linking = this.linking;
        if (!linking) {
            return;
        }
        this.linking = null;
        linking.watcher.disconnect();
        this.root.classList.remove('mussel-diagram-linking');
        this.concealPorts(linking);
        this.layers.candidates.replaceChildren();
        this.clearConnection();
        this.hideReason();
        this.placeSelectionBar();
    }

    clearConnection() {
        this.layers.preview.replaceChildren();
        this.clearMarks();
        this.hideStickyReason();
    }

    concealPorts(drag) {
        for (const element of drag.revealed ?? []) {
            element.removeAttribute('data-revealed');
        }
        drag.revealed = [];
    }

    revealPorts(drag) {
        this.concealPorts(drag);
        const targets = drag.targets.filter(({ port }) => port?.hidden || port?.hover);
        if (targets.length === 0) {
            return;
        }
        const elements = firstById(this.canvas.querySelectorAll('[data-id]'), 'id');
        for (const target of targets) {
            const element = elements.get(target.box.id)?.querySelector(`.mussel-diagram-port[data-port="${CSS.escape(target.port.id)}"]`);
            if (element) {
                element.setAttribute('data-revealed', '');
                drag.revealed.push(element);
            }
        }
    }

    rejectionAt(drag, point, fromEnd) {
        const exact = (PORT_RADIUS + 2) / this.view.zoom;
        for (const box of this.table.boxes.values()) {
            for (const port of box.ports ?? []) {
                if (port.hidden || port.hover || ((box.id === fromEnd.element) && ((drag === this.linking) || (port.id === (fromEnd.port ?? null))))) {
                    continue;
                }
                const position = pointOfPort(box, port);
                if (Math.hypot(position.x - point.x, position.y - point.y) > exact) {
                    continue;
                }
                const reason = drag.check({ element: box.id, port: port.id });
                return reason ? { reason, element: this.element(box.id)?.querySelector(`.mussel-diagram-port[data-port="${CSS.escape(port.id)}"]`) } : null;
            }
        }
        const under = this.hitBoxAt(point, (b) => b.id !== fromEnd.element, true) ?? drag.under;
        const reason = under ? drag.check({ element: under.id, port: null }) : null;
        return reason ? { reason, element: this.element(under.id) } : null;
    }

    previewLine(linkTypeName, d, ...ports) {
        const type = this.schema.linkTypes.get(linkTypeName);
        const attributes = { class: 'mussel-diagram-link-line mussel-diagram-preview-link', d };
        const kind = ports.map((port) => this.schema.portKinds.get(port?.kind)).find(Boolean);
        const style = (type?.style ?? '') + (kind?.style ?? '');
        if (style) {
            attributes.style = style;
        }
        if (type?.sourceMarker) {
            attributes['marker-start'] = `url(#${type.sourceMarker})`;
        }
        if (type?.targetMarker) {
            attributes['marker-end'] = `url(#${type.targetMarker})`;
        }
        return svg('path', attributes);
    }

    reconnectLine(element, d) {
        const attributes = { class: 'mussel-diagram-link-line mussel-diagram-preview-link', d };
        const style = element?.getAttribute('style');
        if (style) {
            attributes.style = style;
        }
        const line = element?.querySelector('.mussel-diagram-link-line');
        for (const name of ['marker-start', 'marker-end']) {
            const value = line?.getAttribute(name);
            if (value) {
                attributes[name] = value;
            }
        }
        return svg('path', attributes);
    }

    startReconnect(press) {
        const link = this.table.links.get(press.hit.id);
        if (!link?.connectable || !this.options.connectEnabled) {
            return false;
        }
        const side = press.hit.side;
        const fixed = side === 'source'
            ? { element: link.target, port: link.targetPort ?? null, band: link.targetBand }
            : { element: link.source, port: link.sourcePort ?? null, band: link.sourceBand };
        const check = (end) => (side === 'source'
            ? checkConnection(this.table, this.schema, end, fixed, link.type, link.id)
            : checkConnection(this.table, this.schema, fixed, end, link.type, link.id));
        const element = this.element(link.id);
        this.beginDrag({
            kind: 'reconnect',
            link,
            side,
            fixed,
            linkType: link.type,
            check,
            target: null,
            element,
            reconnecting: element && !element.hasAttribute('data-reconnecting') ? element : null,
            startVersion: this.table.version,
        });
        this.drag.reconnecting?.setAttribute('data-reconnecting', '');
        this.root.classList.add('mussel-diagram-connecting');
        this.followTargets(this.drag);
        return true;
    }

    drawCandidates(drag) {
        const radius = (PORT_RADIUS + 2) / this.view.zoom;
        const mark = (target, name) => (target.port
            ? svg('circle', { class: name, ...this.portCenter(target), r: radius })
            : svg('rect', { class: name, x: target.box.x, y: target.box.y, width: target.box.w, height: target.box.h }));
        const items = drag.targets.map((target) => mark(target, 'mussel-diagram-candidate'));
        if (drag === this.linking) {
            const box = this.table.boxes.get(drag.from.element);
            items.push(mark({ box, port: findPort(box, drag.from.port) }, 'mussel-diagram-connect-start'));
        }
        this.layers.candidates.replaceChildren(...items);
    }

    portCenter(target) {
        const position = pointOfPort(target.box, target.port);
        return { cx: position.x, cy: position.y };
    }

    portsTapped({ targets, touch, under }) {
        const tapped = touch && under ? targets.filter((target) => target.box.id === under.id) : [];
        return tapped.some((target) => !target.port) ? [] : tapped;
    }

    findTarget(drag, point) {
        const tapped = this.portsTapped(drag);
        const radius = tapped.length > 0 ? Number.POSITIVE_INFINITY : this.options.connectionRadius / this.view.zoom;
        const exact = PORT_RADIUS / this.view.zoom;
        let best = null;
        let bestDistance = Number.POSITIVE_INFINITY;
        for (const target of tapped.length > 0 ? tapped : drag.targets) {
            if (!target.port) {
                continue;
            }
            const position = pointOfPort(target.box, target.port);
            const distance = Math.hypot(position.x - point.x, position.y - point.y);
            if (distance <= exact) {
                return target;
            }
            if ((distance <= radius) && (distance < bestDistance)) {
                best = target;
                bestDistance = distance;
            }
        }
        if (best) {
            return best;
        }
        const wholes = new Map(drag.targets.filter((t) => !t.port).map((t) => [t.box.id, t]));
        const box = this.hitBoxAt(point, (b) => wholes.has(b.id), true) ?? drag.under;
        return this.staysNear(drag, box, point) ? null : (wholes.get(box?.id) ?? null);
    }

    staysNear(drag, box, point) {
        return Boolean(drag.startWorld) && (box?.id === drag.from.element) && (Math.hypot(point.x - drag.startWorld.x, point.y - drag.startWorld.y) * this.view.zoom < SELF_LINK_DISTANCE);
    }

    updateConnect(drag) {
        const fromEnd = drag.kind === 'connect' ? drag.from : drag.fixed;
        const fromBox = this.table.boxes.get(fromEnd.band ?? fromEnd.element);
        if (!fromBox) {
            return;
        }
        this.followTargets(drag);
        const point = drag.world;
        const target = this.findTarget(drag, point);
        drag.target = target;
        this.clearMarks();
        this.hideReason();
        if (target) {
            const element = this.element(target.box.id);
            this.mark(target.port ? element?.querySelector(`.mussel-diagram-port[data-port="${CSS.escape(target.port.id)}"]`) : element, 'data-candidate');
        }
        drag.rejection = target ? null : this.rejectionAt(drag, point, fromEnd);
        if (drag !== this.linking) {
            this.setNotAllowed(!!drag.rejection);
        }
        if (drag.rejection) {
            this.mark(drag.rejection.element, 'data-not-allowed');
            this.showReason(this.reasonText(drag.rejection.reason), drag.point, true);
        }
        const reconnect = drag.kind === 'reconnect';
        const link = reconnect ? null : linkBetween(this.table, drag.from, { element: target?.box.id, port: target?.port?.id }, drag.linkType);
        const route = reconnect ? drag.link : (this.schema.linkTypes.get(link.linkType) ?? DEFAULT_LINK_TYPE);
        const reversed = reconnect ? (drag.side === 'source') : (link.target === drag.from);
        const ends = [[fromBox, fromEnd.band ? undefined : findPort(fromBox, fromEnd.port)], target ? [target.box, target.port] : [{ x: point.x, y: point.y, w: 0, h: 0 }, null]];
        if (this.schema.linkTypes.get(link?.linkType ?? drag.linkType)?.endsAtGroup) {
            this.moveToGroups(ends, fromEnd.element, target?.box.id, point);
        }
        const [source, sink] = reversed ? ends.reverse() : ends;
        drag.carried = reconnect ? this.carried(drag.link, source[0], sink[0], [source[1], sink[1]]) : null;
        const points = drag.carried ?? this.connectPoints(route, source, sink, target ? null : point, drag.link?.id);
        const d = toPath(points, route.form, route.sourceCut, route.targetCut, route.radius);
        drag.preview = reconnect ? this.reconnectLine(drag.element, d) : this.previewLine(link.linkType, d, findPort(fromBox, fromEnd.port), target?.port);
        this.layers.preview.replaceChildren(drag.preview);
    }

    moveToGroups(ends, from, to, point) {
        const { sourceGroup, targetGroup } = to
            ? groupEnds(this.table, from, to)
            : { sourceGroup: outermostGroup(this.table, from, (group) => contains(this.table.boxes.get(group), point)) };
        for (const [i, group] of [sourceGroup, targetGroup].entries()) {
            if (group) {
                ends[i] = [this.table.boxes.get(group), undefined];
            }
        }
    }

    connectPoints(route, [source, sourcePort], [sink, sinkPort], point, linkId) {
        if ((source.id === sink.id) && !(sourcePort && sinkPort)) {
            const loop = nextLoop([...this.table.links.values()].filter((x) => x.id !== linkId), source, sourcePort ?? sinkPort);
            return loopRoute(loop, source, sourcePort, sinkPort, route.form, route.stub);
        }
        if (!point) {
            return routeLink({ form: route.form, stub: route.stub, sourcePort: sourcePort?.id, targetPort: sinkPort?.id }, source, sink, this.options.gridSize);
        }
        const { start, end } = linkAnchors(source, sourcePort, sink, sinkPort, route.form, this.options.gridSize, null);
        const [fixed, free] = source.id ? [start, end] : [end, start];
        free.side = isHorizontal(fixed.side) ? (point.x >= fixed.x ? 'left' : 'right') : (point.y >= fixed.y ? 'top' : 'bottom');
        return routeBetween(start, end, route.form, route.stub, this.options.gridSize);
    }

    finishConnect(drag) {
        this.layers.preview.replaceChildren();
        const target = drag.target;
        if (!target) {
            if (drag.rejection) {
                this.showReason(this.reasonText(drag.rejection.reason), drag.point);
            } else if (drag.kind === 'connect') {
                const fromBox = this.table.boxes.get(drag.from.element);
                const under = this.hitBoxAt(drag.world, null, true);
                if (!under && fromBox) {
                    this.openPicker(drag.from, { kind: 'point', point: drag.world }, drag.point);
                }
            }
            this.clearMarks();
            return;
        }
        const end = { element: target.box.id, port: target.port?.id ?? null };
        if ((drag.kind === 'connect') && end.port && (end.element === drag.from.element) && (end.port === drag.from.port)) {
            return;
        }
        if ((drag.kind === 'reconnect') && (end.element === (drag.side === 'source' ? drag.link.source : drag.link.target)) &&
            (end.port === ((drag.side === 'source' ? drag.link.sourcePort : drag.link.targetPort) ?? null))) {
            return;
        }
        const overlays = drag.preview ? [drag.preview] : [];
        for (const overlay of overlays) {
            this.layers.pending.append(overlay);
        }
        if (drag.kind === 'connect') {
            const { source, target: sink, linkType } = linkBetween(this.table, drag.from, end, drag.linkType);
            this.commit(drag, { saved: new Map(), previous: new Map(), overlays }, (number) => this.dotnet.invokeMethodAsync(
                'CommitConnectAsync', source.element, source.port ?? null, sink.element, sink.port ?? null, linkType, this.table.version, this.rejections, this.selectionArgument(), number));
            return;
        }
        const link = drag.link;
        const moved = drag.side === 'source' ? { source: end.element, sourcePort: end.port } : { target: end.element, targetPort: end.port };
        const groups = link.sourceGroup || link.targetGroup || this.schema.linkTypes.get(link.type)?.endsAtGroup
            ? groupEnds(this.table, moved.source ?? link.source, moved.target ?? link.target)
            : {};
        const previousLinks = applyEntry(this.table.links, link.id, { ...moved, ...groups, lane: null, loop: null, route: drag.carried && flatten(drag.carried) });
        if (previousLinks === null) {
            for (const overlay of overlays) {
                overlay.remove();
            }
            return;
        }
        const saved = new Map();
        this.save(saved, drag.element, 'data-reconnecting');
        drag.element?.setAttribute('data-reconnecting', '');
        this.table.index();
        this.commit(drag, { saved, previous: new Map(), previousLinks, overlays, reconnecting: drag.element }, (number) => this.dotnet.invokeMethodAsync(
            'CommitReconnectAsync', link.id, drag.side, end.element, end.port, drag.startVersion, this.rejections, this.selectionArgument(), number));
    }

    startBoxSelection(press) {
        if (!this.options.boxSelectionEnabled) {
            return false;
        }
        this.beginDrag({ kind: 'select', startWorld: press.world, additive: press.shift, base: press.shift ? new Set(this.selection) : new Set() });
        return true;
    }

    selectionRect(drag) {
        const x = Math.min(drag.startWorld.x, drag.world.x);
        const y = Math.min(drag.startWorld.y, drag.world.y);
        return { x, y, w: Math.abs(drag.world.x - drag.startWorld.x), h: Math.abs(drag.world.y - drag.startWorld.y) };
    }

    updateBoxSelection(drag) {
        const rect = this.selectionRect(drag);
        this.layers.preview.replaceChildren(svg('rect', { class: 'mussel-diagram-box-selection', x: rect.x, y: rect.y, width: rect.w, height: rect.h }));
    }

    finishBoxSelection(drag) {
        this.layers.preview.replaceChildren();
        const rect = this.selectionRect(drag);
        const inside = (b) => (b.x >= rect.x) && (b.y >= rect.y) && (b.x + b.w <= rect.x + rect.w) && (b.y + b.h <= rect.y + rect.h);
        const next = new Set(drag.base);
        for (const box of this.table.boxes.values()) {
            if (box.selectable && inside(box)) {
                next.add(box.id);
            }
        }
        const elements = firstById(this.canvas.querySelectorAll('[data-id]'), 'id');
        for (const link of this.table.links.values()) {
            if (!link.selectable) {
                continue;
            }
            const bounds = elements.get(link.id)?.querySelector('.mussel-diagram-link-hit')?.getBBox?.();
            const ends = [this.table.boxes.get(drawnSource(link)), this.table.boxes.get(drawnTarget(link))];
            if (bounds ? inside({ x: bounds.x, y: bounds.y, w: bounds.width, h: bounds.height }) : ends.every((box) => box && inside(box))) {
                next.add(link.id);
            }
        }
        this.setSelection([...next]);
    }

    pickerTypes(from, placement, linkType) {
        const fromBox = from ? this.table.boxes.get(from.element) : null;
        const items = [];
        for (const type of this.schema.list) {
            if (type.overlay || (((type.max ?? null) !== null) && (this.table.countOfType(type.name) >= type.max))) {
                continue;
            }
            if (!from && !this.inPalette(type)) {
                continue;
            }
            const bounds = this.placementBounds(placement, type);
            const parent = this.placementParent(placement, type, bounds, fromBox);
            if (parent === undefined) {
                continue;
            }
            if (!from) {
                items.push({ type, bounds, parent, link: null });
                continue;
            }
            const virtual = {
                id: '\u0000placed',
                type: type.name,
                kind: type.group ? 'group' : 'node',
                ...bounds,
                parent,
                registered: true,
                connectable: type.connectable,
                whole: type.whole,
                ports: type.ports,
            };
            this.table.boxes.set(virtual.id, virtual);
            let link;
            try {
                link = [...(type.ports ?? []).map((p) => p.id), ...(type.whole ? [null] : [])]
                    .map((port) => linkBetween(this.table, from, { element: virtual.id, port }, linkType))
                    .find((x) => !checkConnection(this.table, this.schema, x.source, x.target, x.linkType, null));
            } finally {
                this.table.boxes.delete(virtual.id);
            }
            if (link) {
                items.push({ type, bounds, parent, link });
            }
        }
        return this.inPickerOrder(items);
    }

    changeTypes({ box, names }) {
        const center = centerOf(box);
        const items = names.map((name) => this.schema.types.get(name)).filter(Boolean).map((type) => ({
            type,
            bounds: type.group ? { x: box.x, y: box.y, w: box.w, h: box.h } : { x: center.x - (type.w / 2), y: center.y - (type.h / 2), w: type.w, h: type.h },
            parent: null,
            link: null,
        }));
        return this.inPickerOrder(items);
    }

    inPickerOrder(items) {
        const rank = (item) => this.schema.order.get(item.type.name) ?? Number.MAX_SAFE_INTEGER;
        return items.sort((a, b) => rank(a) - rank(b));
    }

    placementBounds(placement, type) {
        const size = { w: type.w, h: type.h };
        let bounds;
        if (placement.kind === 'point') {
            bounds = { x: placement.point.x - (size.w / 2), y: placement.point.y - (size.h / 2), w: size.w, h: size.h };
        } else {
            const along = placement.port ? pointOfPort(placement.box, placement.port) : null;
            bounds = placeBeside(placement.box, placement.side, size, this.options.quickAddSpacing, along ? (isHorizontal(placement.side) ? along.y : along.x) : undefined);
        }
        if (this.options.snapToGrid) {
            const anchor = gridAnchor(bounds, !type.group);
            bounds.x += gridSnap(anchor.x, this.options.gridSize) - anchor.x;
            bounds.y += gridSnap(anchor.y, this.options.gridSize) - anchor.y;
        }
        return bounds;
    }

    placementParent(placement, type, bounds, fromBox) {
        if ((placement.kind === 'beside') && fromBox) {
            const parent = this.table.parentBox(fromBox);
            if (canNest(this.schema, type.name, parent)) {
                return this.roomIn(parent);
            }
        }
        const center = centerOf(bounds);
        const group = this.boxAt(center, (box) => (box.kind === 'group') && canNest(this.schema, type.name, box));
        if (group) {
            return this.roomIn(group);
        }
        return canNest(this.schema, type.name, this.table.root) ? this.roomIn(this.table.root) : undefined;
    }

    roomIn(parent) {
        if (!parent) {
            return null;
        }
        return canHold(this.schema, this.table, parent, 1) ? parent.id : undefined;
    }

    openPicker(from, placement, screenPoint) {
        this.closePicker();
        const linkType = from ? this.linkTypeFor(from) : null;
        const items = placement.kind === 'change' ? this.changeTypes(placement) : this.pickerTypes(from, placement, linkType);
        if ((items.length === 0) && (placement.kind !== 'change')) {
            return;
        }
        this.endLinking();
        const element = document.createElement('div');
        element.className = 'mussel-diagram-picker mussel-diagram-nowheel';
        const search = document.createElement('input');
        search.className = 'mussel-diagram-picker-search';
        search.type = 'text';
        search.setAttribute('aria-label', this.schema.texts.searchPlaceholder);
        search.placeholder = this.schema.texts.searchPlaceholder;
        const list = document.createElement('div');
        list.className = 'mussel-diagram-picker-list';
        list.setAttribute('role', 'listbox');
        const description = document.createElement('div');
        description.className = 'mussel-diagram-picker-description';
        element.append(search, list, description);
        this.root.append(element);
        this.picker = { element, search, list, description, items, ...this.pickerOrder(items, ''), active: 0, from, placement, linkType };
        const left = Math.min(Math.max(0, screenPoint.x + 8), Math.max(0, this.size.width - 220));
        const top = Math.min(Math.max(0, screenPoint.y + 8), Math.max(0, this.size.height - 240));
        element.style.left = `${left}px`;
        element.style.top = `${top}px`;
        search.addEventListener('input', () => this.filterPicker());
        search.addEventListener('keydown', (e) => this.onPickerKey(e));
        list.addEventListener('pointerdown', (e) => {
            const option = e.target.closest('[data-type]');
            if (option) {
                e.preventDefault();
                e.stopPropagation();
                this.choosePicker(Number(option.getAttribute('data-index')));
            }
        });
        this.picker.outside = (e) => {
            if (!element.contains(e.target)) {
                this.closePicker();
            }
        };
        document.addEventListener('pointerdown', this.picker.outside, true);
        this.renderPicker();
        this.placeSelectionBar();
        search.focus({ preventScroll: true });
    }

    pickerOrder(items, query) {
        return trimText(query).length > 0 ? { shown: items, recent: 0 } : recentFirst(items, this.recentTypes);
    }

    filterPicker() {
        const picker = this.picker;
        const query = picker.search.value;
        if (this.options.hostSearch && this.dotnet) {
            const token = (picker.token ?? 0) + 1;
            picker.token = token;
            picker.searching = true;
            this.answered(this.dotnet.invokeMethodAsync('SearchTypesAsync', query)).then((names) => {
                if ((this.picker !== picker) || (picker.token !== token)) {
                    return;
                }
                const items = new Map(picker.items.map((x) => [x.type.name, x]));
                picker.searching = false;
                Object.assign(picker, this.pickerOrder(names.map((name) => items.get(name)).filter((x) => x), query));
                picker.active = 0;
                this.renderPicker();
                if (picker.choosing) {
                    picker.choosing = false;
                    this.choosePicker(picker.active);
                }
            }).catch(() => {
                if ((this.picker === picker) && (picker.token === token)) {
                    picker.searching = false;
                    picker.choosing = false;
                }
            });
            return;
        }
        const types = searchTypes(picker.items.map((x) => x.type), query);
        Object.assign(picker, this.pickerOrder(types.map((type) => picker.items.find((x) => x.type === type)), query));
        picker.active = 0;
        this.renderPicker();
    }

    renderPicker() {
        const picker = this.picker;
        const options = picker.shown.map((item, index) => {
            const option = document.createElement('div');
            option.className = 'mussel-diagram-picker-item';
            option.setAttribute('role', 'option');
            option.setAttribute('data-type', item.type.name);
            option.setAttribute('data-index', String(index));
            option.setAttribute('aria-selected', index === picker.active ? 'true' : 'false');
            if ((index === picker.recent) && (index > 0)) {
                option.classList.add('mussel-diagram-picker-after-recent');
            }
            const icon = svg('svg', { class: 'mussel-diagram-picker-icon', viewBox: '0 0 24 24' });
            if (item.type.icon) {
                option.setAttribute('data-icon', item.type.icon);
                icon.append(...iconUses(item.type, { width: 24, height: 24 }));
            } else {
                const sample = { ...item.type, radius: previewRadius(item.type.radius, item.type.w, item.type.h) };
                icon.append(shapeElement(sample, previewBox(item.type.w, item.type.h), item.type.style ? { class: 'mussel-diagram-picker-shape', style: item.type.style } : { class: 'mussel-diagram-picker-shape' }));
            }
            const label = document.createElement('span');
            label.textContent = item.type.label;
            option.title = item.type.description ? `${item.type.label}\n${item.type.description}` : item.type.label;
            option.append(icon, label);
            return option;
        });
        if (options.length === 0) {
            const empty = document.createElement('div');
            empty.className = 'mussel-diagram-picker-empty';
            empty.textContent = this.schema.texts.noMatches;
            options.push(empty);
        }
        picker.list.replaceChildren(...options);
        picker.observer ??= new IntersectionObserver((entries) => this.wantIcons(entries.filter((x) => x.isIntersecting).map((x) => x.target.getAttribute('data-icon'))), { root: picker.list });
        picker.observer.disconnect();
        for (const option of options) {
            if (option.hasAttribute('data-icon')) {
                picker.observer.observe(option);
            }
        }
        this.drawPickerPreview();
        this.describePicker();
    }

    describePicker() {
        const picker = this.picker;
        picker.description.textContent = picker.shown[picker.active]?.type.description ?? '';
    }

    drawPickerPreview() {
        const item = this.picker?.shown[this.picker.active];
        if (!item) {
            this.layers.preview.replaceChildren();
            return;
        }
        const from = this.picker.from;
        if (!from) {
            this.layers.preview.replaceChildren(shapeElement(item.type, item.bounds, { class: 'mussel-diagram-place-frame' }));
            return;
        }
        const { source, target, linkType } = item.link;
        const type = this.schema.linkTypes.get(linkType) ?? DEFAULT_LINK_TYPE;
        const fromBox = this.table.boxes.get(from.element);
        const virtual = { ...item.bounds, id: '\u0000placed', outline: item.type.outline, radius: item.type.radius, edges: item.type.edges, ports: item.type.ports };
        const link = { sourcePort: source.port, targetPort: target.port, form: type.form, stub: type.stub };
        const points = fromBox ? routeLink(link, ...(source === from ? [fromBox, virtual] : [virtual, fromBox]), this.options.gridSize) : [];
        this.layers.preview.replaceChildren(
            shapeElement(item.type, item.bounds, { class: 'mussel-diagram-place-frame' }),
            this.previewLine(linkType, toPath(points, type.form, type.sourceCut, type.targetCut, type.radius), findPort(source === from ? fromBox : virtual, source.port), findPort(source === from ? virtual : fromBox, target.port)));
    }

    onPickerKey(event) {
        const picker = this.picker;
        if (!picker || event.isComposing || (event.keyCode === 229)) {
            return;
        }
        if ((event.key === 'ArrowDown') || (event.key === 'ArrowUp')) {
            event.preventDefault();
            const count = picker.shown.length;
            if (count > 0) {
                this.activatePicker((picker.active + (event.key === 'ArrowDown' ? 1 : count - 1)) % count);
            }
        } else if (event.key === 'Enter') {
            event.preventDefault();
            if (picker.searching) {
                picker.choosing = true;
            } else {
                this.choosePicker(picker.active);
            }
        } else if (event.key === 'Escape') {
            event.preventDefault();
            event.stopPropagation();
            this.closePicker();
            this.focusRoot();
        }
    }

    activatePicker(index) {
        const picker = this.picker;
        picker.list.children[picker.active]?.setAttribute('aria-selected', 'false');
        picker.active = index;
        const option = picker.list.children[index];
        option?.setAttribute('aria-selected', 'true');
        if (option) {
            const list = picker.list;
            const top = option.getBoundingClientRect().top - list.getBoundingClientRect().top + list.scrollTop;
            list.scrollTop = scrollToShow(list.scrollTop, list.clientHeight, top, option.offsetHeight);
        }
        this.drawPickerPreview();
        this.describePicker();
    }

    choosePicker(index) {
        const picker = this.picker;
        const item = picker?.shown[index];
        if (!item || this.waiting) {
            return;
        }
        const { from, placement } = picker;
        this.closePicker();
        const frame = shapeElement(item.type, item.bounds, { class: 'mussel-diagram-place-frame' });
        this.layers.pending.append(frame);
        const center = centerOf(item.bounds);
        const operation = { point: { x: (center.x * this.view.zoom) + this.view.x, y: (center.y * this.view.zoom) + this.view.y } };
        if (placement.kind === 'change') {
            this.commit(operation, { saved: new Map(), previous: new Map(), overlays: [frame] }, (number) => this.dotnet.invokeMethodAsync(
                'CommitTypeAsync', placement.box.id, item.type.name, this.table.version, this.rejections, this.selectionArgument(), number));
            this.focusRoot();
            return;
        }
        if (!from) {
            this.commit(operation, { saved: new Map(), previous: new Map(), overlays: [frame], selectNew: true }, (number) => this.dotnet.invokeMethodAsync(
                'CommitDropAsync', item.type.name, item.bounds.x, item.bounds.y, item.bounds.w, item.bounds.h, item.parent, null, null, this.table.version, this.rejections, this.selectionArgument(), number, null, 0));
            this.focusRoot();
            return;
        }
        this.commit(operation, { saved: new Map(), previous: new Map(), overlays: [frame], selectNew: true }, (number) => this.dotnet.invokeMethodAsync(
            'CommitPlaceAsync', item.type.name, item.bounds.x, item.bounds.y, item.bounds.w, item.bounds.h, item.parent, from.element, from.port ?? null, picker.linkType, this.table.version, this.rejections, this.selectionArgument(), number));
        this.focusRoot();
    }

    closePicker() {
        if (!this.picker) {
            return;
        }
        document.removeEventListener('pointerdown', this.picker.outside, true);
        this.picker.observer?.disconnect();
        this.picker.element.remove();
        this.picker = null;
        this.layers.preview.replaceChildren();
        this.placeSelectionBar();
    }

    currentSelection() {
        return [...this.selection, ...(this.awaitedSelection ?? [])];
    }

    selectionArgument(ids = this.currentSelection()) {
        const changed = changedSelection(ids, this.sentSelection);
        if (changed) {
            this.sentSelection = new Set(changed);
        }
        return changed;
    }

    commit(operation, entry, call) {
        entry.version = null;
        entry.sends = this.selectionSends;
        entry.overlays = entry.overlays ?? [];
        entry.elements = [...entry.saved.keys()];
        entry.written = new Map(entry.elements.map((element) => [element, new Map([...entry.saved.get(element).keys()].map((attribute) => [attribute, markWritten(element, attribute)]))]));
        entry.boxes = new Map([...entry.previous.keys()].map((id) => [id, this.table.boxes.get(id)]));
        entry.links = new Map([...(entry.previousLinks?.keys() ?? [])].map((id) => [id, this.table.links.get(id)]));
        entry.writtenTexts = new Map((entry.texts ?? []).map(([node]) => [node, node.nodeValue]));
        this.pending.push(entry);
        if (!this.options.optimistic) {
            this.waiting = true;
            for (const element of entry.elements) {
                element.setAttribute('data-pending', '');
            }
            for (const overlay of entry.overlays) {
                overlay.setAttribute('data-pending', '');
            }
        }
        this.commits = this.commits.then(() => this.send(entry, operation, call)).then(() => this.afterAnswer());
        this.track(this.commits);
        this.syncSink();
    }

    afterAnswer() {
        if (!this.waiting && !this.sink.value) {
            this.held = null;
        }
        this.syncSink();
        this.flushTyped();
    }

    async send(entry, operation, call) {
        if (!this.pending.includes(entry)) {
            return;
        }
        entry.sent = true;
        this.selectionNumber++;
        let result = null;
        try {
            result = await this.answered(call(this.selectionNumber));
        } catch {
            result = null;
            this.rejections = ALL_REJECTIONS;
            this.sentSelection = null;
        }
        for (const element of entry.elements) {
            element.removeAttribute('data-pending');
        }
        this.waiting = false;
        if (result) {
            this.rejections = result.rejections;
        }
        if (result?.accepted) {
            entry.version = result.version;
            this.settlePending();
            if (entry.selectNew && result.elementId) {
                this.selectNew(result.elementId, entry.sends);
            }
            entry.accepted?.();
            return;
        }
        entry.rejected?.(result?.reason ?? null);
        this.revertFrom(entry);
        if (result?.reason) {
            this.showReason(result.reason, operation.point);
        }
    }

    revertFrom(entry) {
        const index = this.pending.indexOf(entry);
        if (index < 0) {
            return;
        }
        const reverted = this.pending.splice(index);
        for (const item of reverted.reverse()) {
            restore(item.saved, item.written);
            if (this.drag?.saved) {
                revertSaved(this.drag.saved, item);
            }
            if (this.nudge) {
                revertSaved(this.nudge.saved, item);
            }
            for (const [id, box] of item.previous) {
                if (this.table.boxes.has(id) && (this.table.boxes.get(id) === item.boxes.get(id))) {
                    this.table.boxes.set(id, box);
                }
            }
            for (const [id, link] of item.previousLinks ?? []) {
                if (this.table.links.has(id) && (this.table.links.get(id) === item.links.get(id))) {
                    this.table.links.set(id, link);
                }
            }
            for (const overlay of item.overlays) {
                overlay.remove();
            }
            restoreTexts(item.texts, item.writtenTexts);
            item.reconnecting?.removeAttribute('data-reconnecting');
        }
        this.settlePending();
        this.table.index();
        this.placeEditor();
        if (this.drag) {
            this.rebaseDrag(this.drag);
        }
        this.refreshDrag();
        if (this.nudge) {
            this.rebaseNudge();
        }
        this.drawSelection();
    }

    rebaseDrag(drag) {
        if (drag.kind === 'route' ? this.routeLost(drag) : ((drag.kind === 'resize') || (drag.kind === 'move')) && this.dragSetsChanged(drag)) {
            this.cancelDrag(true);
        } else if (drag.kind === 'resize') {
            this.rebaseResize(drag);
        } else if (drag.kind === 'move') {
            this.rebaseMove(drag);
        }
    }

    dragLost(drag) {
        switch (drag.kind) {
            case 'move':
                return [...drag.moving].some((id) => !this.table.boxes.has(id)) || [...drag.links].some((link) => !this.table.links.has(link.id));
            case 'resize':
                return !this.table.boxes.has(drag.id) || [...drag.links].some((link) => !this.table.links.has(link.id));
            case 'connect':
                return !this.table.boxes.has(drag.from.element);
            case 'reconnect':
                return drag.fixed.band ? !this.table.boxes.get(drag.fixed.band)?.folded : !this.table.boxes.has(drag.fixed.element);
            case 'route':
                return this.routeLost(drag);
            default:
                return false;
        }
    }

    dragSetsChanged(drag) {
        if (drag.kind === 'move') {
            const moving = this.table.movingSet(drag.roots);
            if ((moving.size !== drag.moving.size) || [...moving].some((id) => !drag.moving.has(id))) {
                return true;
            }
        }
        const links = this.table.linksOf(drag.kind === 'resize' ? drag.held : drag.moving);
        return (links.size !== drag.links.size) || [...links].some((link) => !drag.links.has(link));
    }

    restoreDrag(drag) {
        restore(drag.saved, drag.written);
        this.settlePending();
    }

    settlePending() {
        const rendered = Number(this.root.dataset.version);
        const kept = [];
        const refit = [];
        for (const [i, entry] of this.pending.entries()) {
            if ((entry.version === null) || (rendered < entry.version)) {
                kept.push(entry);
                continue;
            }
            restoreUnchanged(entry, [...this.pending.slice(i + 1), this.drag, this.nudge].map((x) => x?.saved).filter((x) => x));
            if (entry.fitId) {
                refit.push(entry.fitId);
            }
            for (const overlay of entry.overlays) {
                overlay.remove();
            }
            entry.reconnecting?.removeAttribute('data-reconnecting');
            for (const element of entry.written.keys()) {
                if (element.isConnected && element.classList?.contains('mussel-diagram-link-label-body')) {
                    this.labels?.placeLink(element.parentElement);
                }
            }
        }
        this.pending = kept;
        this.releaseGrasp();
        settleWritten(kept, this.nudge ? new Map([...(this.drag?.written ?? []), ...this.nudge.written]) : this.drag?.written);
        if (refit.length > 0) {
            this.checkFits(refit.map((id) => this.element(id)).filter((element) => element).flatMap((element) => [element, ...element.querySelectorAll(':scope > [data-size]')]));
        }
    }

    showReason(text, point, sticky) {
        this.hideReason();
        const reason = document.createElement('div');
        reason.className = 'mussel-diagram-reason';
        reason.textContent = text;
        const at = point ?? { x: this.size.width / 2, y: this.size.height / 2 };
        reason.style.left = `${at.x}px`;
        reason.style.top = `${at.y}px`;
        this.root.append(reason);
        this.reason = { element: reason, timer: sticky ? 0 : setTimeout(() => this.hideReason(), REASON_DURATION) };
    }

    hideReason() {
        if (!this.reason) {
            return;
        }
        clearTimeout(this.reason.timer);
        this.reason.element.remove();
        this.reason = null;
    }

    hideStickyReason() {
        if (this.reason?.timer === 0) {
            this.hideReason();
        }
    }

    setSpace(down) {
        this.spaceDown = down;
        this.root.classList.toggle('mussel-diagram-space', down);
    }

    onKeyDown(event) {
        this.updateModifiers(event);
        const key = !event.isComposing && (event.keyCode !== 229) ? keyName(event, this.mac) : null;
        if (this.picker?.element.contains(event.target) || this.bar?.element.contains(event.target)) {
            if (this.stopsHistory(event, key)) {
                event.preventDefault();
            }
            return;
        }
        const command = key && (event.key !== 'Escape') ? this.commandMap.get(commandKey(key)) : undefined;
        const move = Boolean(command) && KEY_MOVES.has(command.name);
        if ((key && !move) || (event.keyCode === 229)) {
            const holds = (event.keyCode === 229) && (event.target === this.sink) && !this.sink.readOnly && !this.waiting && !this.held;
            if (holds) {
                this.held = this.typingTarget();
            }
            this.flushNudge();
            if (holds && !this.waiting) {
                this.held = null;
            }
        }
        if (command && !this.isTyping(event, key)) {
            if (this.options.picking && !VIEW_COMMANDS.has(command.name)) {
                event.preventDefault();
                return;
            }
            if (this.drag || this.pan || this.pinch || this.external || (this.waiting && !command.local) || (move && (this.waiting || this.press))) {
                event.preventDefault();
                return;
            }
            if (move && command.local) {
                if (this.keyCommand(command.name)) {
                    event.preventDefault();
                    return;
                }
            } else if (KEY_SELECTS.has(command.name) && command.local) {
                if (this.selectCommand(command.name)) {
                    event.preventDefault();
                    return;
                }
            } else if (this.leavesAtEnd(command)) {
                this.setSelection([]);
            } else if (command.usesPasteEvent && command.enabled && (commandKey(key) === commandKey('Ctrl+V'))) {
                return;
            } else if (command.enabled || (this.busy() && !command.local)) {
                event.preventDefault();
                this.runCommand(command);
                return;
            } else if (commandKey(key) === commandKey('Ctrl+Shift+V')) {
                event.preventDefault();
                return;
            }
        }
        if (this.stopsHistory(event, key)) {
            event.preventDefault();
            return;
        }
        if (this.options.contextMenu && this.dotnet && !event.isComposing && isMenuKey(keyName(event, this.mac)) && (this.isSurface(event.target) || !event.target?.closest?.(INPUT_SELECTOR))) {
            event.preventDefault();
            this.swallowKeyMenu();
            if (!this.drag && !this.pan && !this.pinch && !this.external && !this.press && !this.options.picking) {
                this.requestKeyMenu();
            }
            return;
        }
        if (this.editor && (event.target === this.editor.input)) {
            return;
        }
        if ((event.code === 'Space') && event.repeat && this.spaceDown) {
            event.preventDefault();
            return;
        }
        if ((event.code === 'Space') && !event.repeat && !event.isComposing && this.options.panEnabled && !this.isTyping(event, 'Space')) {
            event.preventDefault();
            this.setSpace(true);
            return;
        }
        if (event.target === this.sink) {
            this.onIdleKey(event);
        }
        if (this.isSurface(event.target) && scrollsPage(key, this.mac)) {
            event.preventDefault();
        }
        if (event.key === 'Escape') {
            if (this.picker) {
                this.closePicker();
            } else if (this.drag) {
                this.cancelDrag();
            } else if (this.pinch) {
                this.pinch = null;
                this.settle();
            } else if (this.pan) {
                this.endPan();
            } else if (!event.defaultPrevented) {
                if (this.options.picking || this.placing) {
                    this.cancelTool();
                } else if (this.linking) {
                    this.endLinking();
                } else if (this.options.selectionEnabled) {
                    this.setSelection([]);
                }
            }
        }
    }

    onKeyUp(event) {
        this.updateModifiers(event);
        if (event.code === 'Space') {
            this.setSpace(false);
        }
    }

    updateModifiers(event) {
        if (this.drag && ((event.key === 'Shift') || (event.key === 'Alt'))) {
            this.drag.shift = event.shiftKey;
            this.drag.alt = event.altKey;
            this.requestFrame();
        }
    }

    updatePlacement(event) {
        const state = this.external ?? this.placing;
        if (!state || this.drag || (event.key !== 'Alt') || (state.alt === event.altKey)) {
            return;
        }
        state.alt = event.altKey;
        if (state === this.placing) {
            this.requestFrame();
        } else if (state.inside) {
            this.updateExternal(state);
        }
    }

    onResize() {
        const width = this.root.clientWidth;
        const height = this.root.clientHeight;
        if ((width === this.size.width) && (height === this.size.height)) {
            return;
        }
        if (this.glide) {
            this.clearGlide();
        }
        this.view = { ...this.view, x: this.view.x + ((width - this.size.width) / 2), y: this.view.y + ((height - this.size.height) / 2) };
        this.size = { width, height };
        const fit = (width > 0) && (height > 0) ? this.unfitted : null;
        if (fit) {
            this.unfitted = null;
            fit();
            return;
        }
        this.applyView();
        this.notifyViewport();
    }

    selectNew(id, sends) {
        if (!this.options.selectionEnabled || (this.selectionSends !== sends)) {
            return;
        }
        if (!this.table.boxes.has(id) && !this.table.links.has(id)) {
            this.selectWhenAdded = { id, sends };
            return;
        }
        this.setSelection([id]);
        for (const entry of this.pending) {
            if (entry.sends === sends) {
                entry.sends = this.selectionSends;
            }
        }
    }

    setCommands(commands) {
        this.commandMap = new Map();
        this.commandNames = new Map();
        for (const command of commands) {
            this.commandNames.set(command.name, command);
            for (const key of command.keys) {
                this.commandMap.set(commandKey(key), command);
            }
        }
        this.afterAnswer();
    }

    setPaletteTypes(names) {
        this.paletteTypes = names ? new Set(names) : null;
    }

    setRecentTypes(names) {
        this.recentTypes = names ?? [];
    }

    inPalette(type) {
        return type.palette && (!this.paletteTypes || this.paletteTypes.has(type.name));
    }

    isSurface(target) {
        return (target === this.root) || ((target === this.sink) && !this.editor);
    }

    isTyping(event, key) {
        const target = event.target;
        if (this.isSurface(target) || !target?.closest?.(INPUT_SELECTOR)) {
            return false;
        }
        if (/^F\d{1,2}$/.test(event.key ?? '')) {
            return false;
        }
        const plain = !event.ctrlKey && !event.metaKey && !event.altKey;
        return plain || TYPING_KEYS.has(key) || ARROW_KEYS.has(event.key);
    }

    historyKey(key) {
        return this.mac ? ((key === 'Ctrl+ArrowLeft') || (key === 'Ctrl+ArrowRight')) : ((key === 'Alt+ArrowLeft') || (key === 'Alt+ArrowRight'));
    }

    stopsHistory(event, key) {
        return Boolean(key) && this.historyKey(key) && (this.selection.size > 0) && (!this.mac || this.isSurface(event.target) || !isTextField(event.target));
    }

    runCommand(command, entry = null, pasted = null) {
        if (command.local) {
            switch (command.name) {
                case 'SelectAll':
                    this.selectAll();
                    return;
                case 'ClearSelection':
                    this.setSelection([]);
                    return;
                case 'ZoomIn':
                    this.zoomStep(1);
                    return;
                case 'ZoomOut':
                    this.zoomStep(-1);
                    return;
                case 'ResetZoom':
                    this.resetZoom();
                    return;
                case 'ZoomToFit':
                    this.fitAll(20);
                    return;
                case 'ZoomToSelection':
                    this.fitSelection(20);
                    return;
                default:
                    break;
            }
        }
        const selection = this.currentSelection();
        const sends = this.selectionSends;
        const version = this.table.version;
        const pointer = this.pointerInView();
        const at = pointer ? this.toWorld(pointer) : null;
        const write = command.writesClipboard ? openClipboardWrite(['text/html', 'text/plain']) : null;
        this.copies += command.writesClipboard ? 1 : 0;
        const run = this.commandChain.then(async () => {
            await this.whenIdle();
            if (entry && (entry.version === null)) {
                return;
            }
            if (this.dotnet && ((this.selectionsInFlight.size > 0) || this.commandFor(command.name)?.enabled)) {
                const replaced = changedSelection(this.currentSelection(), new Set(selection)) !== null;
                this.selectionNumber++;
                this.pasted = pasted;
                this.copyWrite = write;
                await this.answered(this.dotnet.invokeMethodAsync('ExecuteCommandAsync', command.name, version, this.selectionArgument(selection), this.selectionNumber, at?.x ?? null, at?.y ?? null));
                const current = (this.selectionSends === sends) && !replaced ? null : this.selectionArgument();
                if (current) {
                    this.sendSelection(current);
                }
            }
        }).catch(() => {
            this.sentSelection = null;
        }).finally(() => {
            this.pasted = null;
            this.copyWrite = null;
            this.copies -= command.writesClipboard ? 1 : 0;
            write?.reject();
        });
        this.commandChain = run;
        this.track(run, this.commandsInFlight);
    }

    commandFor(name) {
        return this.commandNames.get(name);
    }

    track(promise, set = this.inFlight) {
        set.add(promise);
        promise.finally(() => set.delete(promise));
        return promise;
    }

    answered(promise) {
        let timer = 0;
        const limit = new Promise((_, reject) => {
            timer = setTimeout(() => reject(new Error('No answer')), this.answerLimit);
        });
        return Promise.race([promise, limit]).finally(() => clearTimeout(timer));
    }

    busy() {
        return (this.inFlight.size + this.commandsInFlight.size + this.selectionsInFlight.size) > 0;
    }

    async whenIdle() {
        while (this.inFlight.size > 0) {
            await Promise.allSettled([...this.inFlight]);
        }
    }

    leavesAtEnd(command) {
        return KEY_SELECTS.has(command.name) && command.builtin && command.enabled && !this.busy() && (this.selectTarget(command.name) === null);
    }

    selectCommand(name) {
        const target = this.selectTarget(name);
        if (target === null) {
            this.setSelection([]);
            return false;
        }
        if (target === undefined) {
            return false;
        }
        this.setSelection([target]);
        this.revealSelection();
        return true;
    }

    selectAfter(name, entry) {
        if (!entry) {
            this.selectCommand(name);
            return;
        }
        const run = this.commandChain.then(async () => {
            await this.whenIdle();
            if (entry.version === null) {
                return;
            }
            const target = this.selectTarget(name);
            if (typeof target === 'string') {
                this.setSelection([target]);
                this.revealSelection();
            }
        }).catch(() => {});
        this.commandChain = run;
        this.track(run, this.commandsInFlight);
    }

    selectTarget(name) {
        if (!this.options.selectionEnabled || !KEY_SELECTS.has(name)) {
            return undefined;
        }
        if ((name === 'SelectNext') || (name === 'SelectPrevious')) {
            return this.tabTarget(name === 'SelectNext');
        }
        const direction = SELECT_DIRECTIONS.get(name);
        if (direction) {
            return this.table.neighborOf([...this.selection], this.toWorld(this.centerPoint()), direction) ?? undefined;
        }
        const first = [...this.selection].find((id) => this.table.boxes.has(id));
        return first ? (this.table.familyTarget(first, name) ?? undefined) : undefined;
    }

    tabTarget(forward) {
        const current = [...this.selection][0];
        if (current === undefined) {
            return undefined;
        }
        const order = this.table.tabOrder(current);
        const at = order.indexOf(current);
        if (at < 0) {
            return order.length > 0 ? order[forward ? 0 : order.length - 1] : undefined;
        }
        const next = at + (forward ? 1 : -1);
        return (next >= 0) && (next < order.length) ? order[next] : null;
    }

    selectAll() {
        if (!this.options.selectionEnabled) {
            return;
        }
        const ids = [];
        for (const box of this.table.boxes.values()) {
            if (box.selectable) {
                ids.push(box.id);
            }
        }
        for (const link of this.table.links.values()) {
            if (link.selectable) {
                ids.push(link.id);
            }
        }
        this.setSelection(ids);
    }

    centerPoint() {
        return { x: this.size.width / 2, y: this.size.height / 2 };
    }

    pointerInView() {
        const pointer = this.lastPointer;
        return pointer && (pointer.x >= 0) && (pointer.y >= 0) && (pointer.x <= this.size.width) && (pointer.y <= this.size.height) ? pointer : null;
    }

    zoomStep(direction) {
        if (!this.options.zoomEnabled) {
            return;
        }
        const left = this.leaveView();
        const zoom = nextZoom(this.view.zoom, direction, this.options.minZoom, this.options.maxZoom);
        this.view = zoomAround(this.view, zoom / this.view.zoom, this.centerPoint());
        this.enterView(left);
    }

    resetZoom() {
        if (!this.options.zoomEnabled) {
            return;
        }
        const left = this.leaveView();
        this.view = zoomAround(this.view, limitFactor(this.view.zoom, 1 / this.view.zoom, this.options.minZoom, this.options.maxZoom), this.centerPoint());
        this.enterView(left);
    }

    boundsOf(ids) {
        return elementBounds(this.table, ids);
    }

    fitAll(margin) {
        const bounds = this.boundsOf([...this.table.boxes.keys(), ...[...this.table.links.values()].filter((link) => link.route).map((link) => link.id)]);
        if (bounds) {
            this.fit(bounds, margin);
        }
    }

    fitSelection(margin) {
        const bounds = this.boundsOf([...this.selection]);
        if (bounds) {
            this.fitTo(bounds, margin);
            this.fitWhenShown(() => this.fitTo(bounds, margin));
        }
    }

    revealSelection() {
        const bounds = this.boundsOf([...this.selection]);
        if (!bounds) {
            return;
        }
        const left = this.leaveView();
        const shift = revealShift(this.view, this.size.width, this.size.height, bounds, REVEAL_MARGIN, true);
        if ((left.view !== this.view) || (shift.x !== 0) || (shift.y !== 0)) {
            this.unfitted = null;
            this.view = { ...this.view, x: this.view.x + shift.x, y: this.view.y + shift.y };
            this.enterView(left);
        }
    }

    revealEditing(id, input, label) {
        this.arrive();
        const bounds = this.boundsOf([id]);
        if (!bounds) {
            return;
        }
        const { x, y, zoom } = this.view;
        const text = label?.getBoundingClientRect();
        const shown = Boolean(text) && ((text.width > 0) || (text.height > 0));
        const start = shown ? this.point({ clientX: text.left, clientY: text.top }) : { x: input.offsetLeft, y: input.offsetTop };
        const editing = { x: (start.x - x) / zoom, y: (start.y - y) / zoom, width: (shown ? text.width : input.offsetWidth) / zoom, height: (shown ? text.height : input.offsetHeight) / zoom };
        const left = Math.min(bounds.x, editing.x);
        const top = Math.min(bounds.y, editing.y);
        const rect = { x: left, y: top, width: Math.max(bounds.x + bounds.width, editing.x + editing.width) - left, height: Math.max(bounds.y + bounds.height, editing.y + editing.height) - top };
        if ((rect.width * zoom) > (this.size.width - (REVEAL_MARGIN * 2))) {
            rect.x = editing.x;
            rect.width = editing.width;
        }
        if ((rect.height * zoom) > (this.size.height - (REVEAL_MARGIN * 2))) {
            rect.y = editing.y;
            rect.height = editing.height;
        }
        this.shiftView(revealShift(this.view, this.size.width, this.size.height, rect, REVEAL_MARGIN, true));
    }

    shiftView(shift) {
        if ((shift.x === 0) && (shift.y === 0)) {
            return;
        }
        this.unfitted = null;
        this.view = { ...this.view, x: this.view.x + shift.x, y: this.view.y + shift.y };
        this.applyView();
        this.notifyViewport();
    }

    centerOn(id) {
        const bounds = this.boundsOf([id]);
        if (!bounds) {
            return;
        }
        const left = this.leaveView();
        this.setCenter(bounds.x + (bounds.width / 2), bounds.y + (bounds.height / 2));
        this.enterView(left);
    }

    centerAt(x, y) {
        this.foldGesture();
        this.setCenter(x, y);
        this.applyView();
    }

    scrollTo(x, y) {
        this.foldGesture();
        this.unfitted = null;
        const zoom = this.view.zoom;
        this.view = { zoom, x: x === null ? this.view.x : -x * zoom, y: y === null ? this.view.y : -y * zoom };
        this.applyView();
    }

    setCenter(x, y) {
        this.unfitted = null;
        const zoom = this.view.zoom;
        this.view = { zoom, x: (this.size.width / 2) - (x * zoom), y: (this.size.height / 2) - (y * zoom) };
    }

    focus() {
        (this.penOrTouch ? this.root : this.sink).focus({ preventScroll: true });
        this.showRing();
    }

    focusRoot() {
        if (this.editor && !this.penOrTouch && (document.activeElement === this.sink)) {
            this.finishEdit(true);
        }
        (this.penOrTouch ? this.root : this.sink).focus({ preventScroll: true, focusVisible: !this.pointerInput });
        this.showRing();
    }

    showRing() {
        this.root.toggleAttribute('data-focus-ring', (document.activeElement === this.sink) && !this.editor && !this.pointerInput);
    }

    typingTarget() {
        if (this.editor || this.options.picking || (this.selection.size !== 1)) {
            return null;
        }
        const state = typingState(this.commandNames.get('EditText'), this.selectionsInFlight.size > 0, this.waiting);
        if (!state) {
            return null;
        }
        const [id] = this.selection;
        const slot = this.editableSlots(id)[0];
        const label = slot ? this.slotElement(this.element(id), slot.name) : null;
        if (!slot || (!label && !this.table.links.has(id))) {
            return null;
        }
        return { id, slot: slot.name, label, waits: state === 'wait' };
    }

    syncSink() {
        if (this.editor) {
            return;
        }
        const target = this.typingTarget();
        this.sink.readOnly = !target || (target.waits && !this.held);
        if (document.activeElement === this.sink) {
            this.placeSink(target);
        } else {
            this.sinkPlaced = false;
        }
    }

    placeSink(target = this.typingTarget()) {
        this.sinkPlaced = true;
        if (target) {
            this.placeInput({ id: target.id, slot: target.slot, label: target.label, input: this.sink, template: Boolean(this.table.boxes.get(target.id)?.texts) });
        } else {
            this.sink.removeAttribute('style');
        }
    }

    queueTyped(id, slot, character) {
        if ((this.typed?.id !== id) || (this.typed.slot !== slot)) {
            this.typed = { id, slot, text: '' };
        }
        this.typed.text += character;
    }

    onIdleKey(event) {
        if (event.defaultPrevented || event.isComposing || (event.keyCode === 229)) {
            if (event.keyCode === 229) {
                this.placeTyping(this.typingTarget());
            }
            return;
        }
        const character = typedCharacter(event, this.mac);
        if (!this.sink.readOnly && (character === ' ') && !this.typed) {
            event.preventDefault();
            return;
        }
        if (character === null) {
            return;
        }
        const target = this.typingTarget();
        if (this.typed || target?.waits) {
            event.preventDefault();
            if (target) {
                this.queueTyped(target.id, target.slot, character);
            }
            return;
        }
        this.placeTyping(target);
    }

    placeTyping(target) {
        if (!this.sinkPlaced) {
            this.placeSink(target);
        }
        if (this.typingAllowed(target)) {
            this.revealEditing(target.id, this.sink, target.label);
            if (!this.sinkPlaced) {
                this.placeSink(target);
            }
        }
    }

    onSinkInput(event) {
        if (this.editor) {
            this.placeEditor();
            return;
        }
        if (((event.inputType === 'insertText') || event.isComposing) && this.startTyping()) {
            return;
        }
        if (!event.isComposing) {
            this.sink.value = '';
        }
    }

    startTyping() {
        this.flushNudge();
        const target = this.typingTarget();
        if (!this.typingAllowed(target)) {
            return false;
        }
        this.openEditor(target.id, target.slot, true);
        return true;
    }

    typingAllowed(target) {
        return Boolean(target) && !target.waits && !this.drag && !this.pan && !this.pinch && !this.external && !this.press && !this.picker;
    }

    flushTyped() {
        const typed = this.typed;
        if (!typed || this.waiting || this.editor?.pending) {
            return;
        }
        const editor = this.editor;
        if (editor) {
            this.typed = null;
            if ((editor.id === typed.id) && (editor.slot === typed.slot)) {
                editor.input.setRangeText(typed.text, editor.input.selectionStart, editor.input.selectionEnd, 'end');
                this.placeEditor();
            }
            return;
        }
        const target = this.typingTarget();
        if (target?.waits) {
            return;
        }
        this.typed = null;
        if ((target?.id === typed.id) && (target.slot === typed.slot) && (document.activeElement === this.sink) && this.startTyping()) {
            this.sink.value = typed.text;
            this.placeEditor();
        }
    }

    pickType(id, names) {
        const box = this.table.boxes.get(id);
        if (!box || this.waiting || this.drag || this.external) {
            return;
        }
        this.arrive();
        const { right, top } = screenRect(box, this.view, null);
        this.openPicker(null, { kind: 'change', box, names }, { x: right, y: top });
    }

    quickAdd(x, y) {
        if (!this.options.dropEnabled || this.waiting || this.drag || this.external) {
            return;
        }
        this.arrive();
        let screen;
        if ((x === undefined) || (x === null)) {
            screen = this.pointerInView() ?? this.centerPoint();
        } else {
            screen = { x: (x * this.view.zoom) + this.view.x, y: (y * this.view.zoom) + this.view.y };
        }
        this.openPicker(null, { kind: 'point', point: this.toWorld(screen) }, screen);
    }

    notifyClick(press, twice) {
        const kind = press.hit.kind;
        if (this.options.picking || ((kind !== 'element') && (kind !== 'background'))) {
            return;
        }
        const keys = press.keys ?? {};
        this.dotnet?.invokeMethodAsync('OnClickedAsync', kind === 'element' ? press.hit.id : null, press.world.x, press.world.y, !!keys.shift, !!keys.ctrl, !!keys.alt, !!keys.meta, twice).catch(() => { });
    }

    onDoubleClick(event) {
        const under = document.elementFromPoint(event.clientX, event.clientY) ?? event.target;
        if (this.placing || this.options.picking || this.placed || this.placedBefore || this.drag || this.editor || this.picker || under.closest?.(NO_DRAG_SELECTOR) || this.bar?.element.contains(under)) {
            return;
        }
        const hit = this.pressTarget({ target: under, clientX: event.clientX, clientY: event.clientY });
        if (this.linking?.from.element === hit.id) {
            this.endLinking();
        }
        if (hit.route?.part === 'bend') {
            this.removeBend(hit, this.point(event));
            return;
        }
        if ((hit.kind === 'element') && !this.panTool()) {
            const slot = this.slotAt(hit.id, event);
            if (slot) {
                if (this.selectionTarget(hit.id) !== hit.id) {
                    this.setSelection([hit.id]);
                }
                this.editText(hit.id, slot);
                return;
            }
        }
        const point = this.point(event);
        this.notifyClick({ hit, world: this.toWorld(point), keys: { shift: event.shiftKey, ctrl: event.ctrlKey, alt: event.altKey, meta: event.metaKey } }, true);
    }

    editableSlots(id) {
        if (!this.options.textEditEnabled) {
            return [];
        }
        const box = this.table.boxes.get(id);
        if (box) {
            return box.editable ? (this.schema.types.get(box.type)?.slots ?? []).filter((x) => x.editable) : [];
        }
        const link = this.table.links.get(id);
        return link?.editable ? (this.schema.linkTypes.get(link.type)?.slots ?? []).filter((x) => x.editable) : [];
    }

    slotAt(id, event) {
        const slots = this.editableSlots(id);
        if (slots.length === 0) {
            return null;
        }
        const element = this.element(id);
        for (const slot of slots) {
            const label = this.slotElement(element, slot.name);
            const rect = label?.getBoundingClientRect();
            if (rect && (rect.width > 0) && (event.clientX >= rect.left - 4) && (event.clientX <= rect.right + 4) && (event.clientY >= rect.top - 4) && (event.clientY <= rect.bottom + 4)) {
                return slot.name;
            }
        }
        const first = slots[0];
        const label = this.slotElement(element, first.name);
        if (this.table.links.has(id)) {
            return !label || !label.getAttribute('data-label') || label.hasAttribute('data-default') ? first.name : null;
        }
        const box = this.table.boxes.get(id);
        if ((box?.kind !== 'node') || !label) {
            return null;
        }
        if (box.texts) {
            return box.texts[first.name] ? null : first.name;
        }
        return !label.getAttribute('data-label') || label.hasAttribute('data-default') ? first.name : null;
    }

    slotElement(element, slot) {
        if (!element) {
            return null;
        }
        const name = CSS.escape(slot);
        if (element.classList.contains('mussel-diagram-link')) {
            return element.querySelector(`:scope > .mussel-diagram-link-label .mussel-diagram-label[data-slot="${name}"]`);
        }
        return element.hasAttribute('data-template')
            ? element.querySelector(`[data-slot="${name}"]`)
            : element.querySelector(`:scope > .mussel-diagram-label[data-slot="${name}"]`);
    }

    currentText(id, slot, label) {
        const texts = this.table.boxes.get(id)?.texts;
        if (texts) {
            return texts[slot] ?? '';
        }
        if (!label) {
            return '';
        }
        return label.hasAttribute('data-default') ? '' : (label.getAttribute('data-label') ?? '');
    }

    editText(id, slot) {
        this.flushNudge();
        if (this.waiting || this.drag || this.external) {
            return;
        }
        const definition = this.editableSlots(id).find((x) => x.name === slot);
        const label = this.slotElement(this.element(id), slot);
        if (!definition || (!label && !this.table.links.has(id)) || ((this.editor?.id === id) && (this.editor.slot === slot))) {
            return;
        }
        this.finishEdit(true);
        if (this.editor || this.waiting) {
            return;
        }
        this.openEditor(id, slot, false);
    }

    openEditor(id, slot, typed) {
        const definition = this.editableSlots(id).find((x) => x.name === slot);
        const label = this.slotElement(this.element(id), slot);
        this.endLinking();
        this.hideReason();
        this.setSpace(false);
        const texts = this.table.boxes.get(id)?.texts;
        const isDefault = texts ? !texts[slot] : (label?.hasAttribute('data-default') ?? true);
        const text = this.currentText(id, slot, label);
        const input = this.sink;
        if (!typed) {
            input.value = text;
        }
        input.placeholder = texts ? (definition.placeholder ?? '') : (isDefault ? (label?.getAttribute('data-label') ?? definition.placeholder ?? '') : '');
        input.readOnly = false;
        input.classList.add('mussel-diagram-text-editor');
        input.setAttribute('aria-label', slot);
        this.editor = { id, slot, label, input, text: editedText(text, definition.maxLines), held: [id], startVersion: this.table.version, maxLines: definition.maxLines, pending: false, template: !!texts };
        label?.setAttribute('data-editing', '');
        this.showRing();
        this.placeEditor();
        this.revealEditing(id, input, label);
        this.placeSelectionBar();
        if (!typed) {
            input.focus({ preventScroll: true });
            input.select();
        }
    }

    placeEditor() {
        if (this.editor) {
            this.placeInput(this.editor);
        } else {
            this.sinkPlaced = false;
        }
    }

    placeInput(editor) {
        if (this.table.links.has(editor.id)) {
            this.placeLinkEditor(editor);
            return;
        }
        const box = this.table.boxes.get(editor.id);
        if (!box) {
            return;
        }
        const label = editor.label;
        const style = getComputedStyle(label);
        const fontSize = parseFloat(style.fontSize) || 12;
        if (editor.template) {
            this.placeTemplateEditor(editor, style, fontSize);
            return;
        }
        const limit = Number(label.getAttribute('data-width'));
        const width = label.parentElement?.hasAttribute('data-fit')
            ? Math.min(limit || Number.POSITIVE_INFINITY, Math.max(box.w - (2 * LABEL_PADDING), this.labels.measure(label, editor.input.value || editor.input.placeholder).width + fontSize))
            : (limit || box.w);
        const anchor = label.getAttribute('text-anchor') ?? 'start';
        const valign = label.getAttribute('data-valign') ?? 'top';
        const x = Number(label.getAttribute('x')) || 0;
        const y = Number(label.getAttribute('y')) || 0;
        const lines = Math.max(1, editor.input.value.split('\n').length);
        const height = lines * fontSize * LINE_HEIGHT;
        const left = anchor === 'middle' ? x - (width / 2) : (anchor === 'end' ? x - width : x);
        const top = valign === 'middle' ? y - (height / 2) : (valign === 'bottom' ? y - height : y);
        const zoom = this.view.zoom;
        const input = editor.input;
        input.style.left = `${((box.x + left) * zoom) + this.view.x}px`;
        input.style.top = `${((box.y + top) * zoom) + this.view.y}px`;
        input.style.width = `${width * zoom}px`;
        input.style.fontSize = `${fontSize * zoom}px`;
        input.style.fontFamily = style.fontFamily;
        input.style.fontWeight = style.fontWeight;
        input.style.textAlign = anchor === 'middle' ? 'center' : (anchor === 'end' ? 'right' : 'left');
        input.style.height = 'auto';
        input.style.height = `${input.scrollHeight}px`;
    }

    placeLinkEditor(editor) {
        const link = this.table.links.get(editor.id);
        const element = this.element(editor.id);
        const label = editor.label;
        const style = getComputedStyle(label ?? element ?? this.canvas);
        const fontSize = parseFloat(style.fontSize) || 12;
        let center;
        let width;
        if (label) {
            const group = label.closest('.mussel-diagram-link-label');
            const at = translateOf(group?.getAttribute('transform'));
            const offset = translateOf(group?.querySelector(':scope > .mussel-diagram-link-label-body')?.getAttribute('transform'));
            center = { x: at.x + offset.x, y: at.y + offset.y };
            width = Number(label.getAttribute('data-width')) || Math.max(group?.musselBox?.w ?? 0, LINK_EDITOR_WIDTH);
        } else {
            const slot = (this.schema.linkTypes.get(link.type)?.slots ?? []).find((x) => x.name === editor.slot);
            const line = linePoints(routePoints(element?.querySelector(':scope > .mussel-diagram-link-hit')?.getAttribute('d')), link.form);
            center = pointAlong(line, slot?.placement ?? 'middle', slot?.distance ?? 0);
            width = slot?.width || LINK_EDITOR_WIDTH;
        }
        const lines = Math.max(1, editor.input.value.split('\n').length);
        const height = lines * fontSize * LINE_HEIGHT;
        const zoom = this.view.zoom;
        const input = editor.input;
        input.style.left = `${((center.x - (width / 2)) * zoom) + this.view.x}px`;
        input.style.top = `${((center.y - (height / 2)) * zoom) + this.view.y}px`;
        input.style.width = `${width * zoom}px`;
        input.style.fontSize = `${fontSize * zoom}px`;
        input.style.fontFamily = style.fontFamily;
        input.style.fontWeight = style.fontWeight;
        input.style.textAlign = 'center';
        input.style.height = 'auto';
        input.style.height = `${input.scrollHeight}px`;
    }

    placeTemplateEditor(editor, style, fontSize) {
        const zoom = this.view.zoom;
        const rect = editor.label.getBoundingClientRect();
        const root = this.root.getBoundingClientRect();
        const width = Math.max(rect.width, 80 * zoom);
        const align = (style.textAnchor === 'middle') || (style.textAlign === 'center') ? 'center' : ((style.textAnchor === 'end') || (style.textAlign === 'right') ? 'right' : 'left');
        const left = align === 'center' ? rect.left + (rect.width / 2) - (width / 2) : (align === 'right' ? rect.right - width : rect.left);
        const top = rect.height > 0 ? rect.top : rect.top - (fontSize * zoom);
        const input = editor.input;
        input.style.left = `${left - root.left}px`;
        input.style.top = `${top - root.top}px`;
        input.style.width = `${width}px`;
        input.style.fontSize = `${fontSize * zoom}px`;
        input.style.fontFamily = style.fontFamily;
        input.style.fontWeight = style.fontWeight;
        input.style.textAlign = align;
        input.style.height = 'auto';
        input.style.height = `${input.scrollHeight}px`;
    }

    onEditorKey(event) {
        const editor = this.editor;
        if (!editor || event.isComposing || (event.keyCode === 229)) {
            return;
        }
        if ((event.key === 'Enter') && ((performance.now() - this.compositionEnded) < COMPOSITION_ENTER_GUARD)) {
            event.preventDefault();
            event.stopPropagation();
            return;
        }
        if (editor.pending) {
            const character = typedCharacter(event, this.mac);
            if ((character !== null) && ((character !== ' ') || this.typed)) {
                event.preventDefault();
                event.stopPropagation();
                this.queueTyped(editor.id, editor.slot, character);
                return;
            }
        }
        const key = (event.key === 'Escape') || (event.key === 'Enter') ? null : keyName(event, this.mac);
        const command = key ? this.commandMap.get(commandKey(key)) : undefined;
        if (command && ((key === 'Tab') || (key === 'Shift+Tab'))) {
            if (this.drag || this.pan || this.pinch || this.external || (this.waiting && !command.local)) {
                event.preventDefault();
                event.stopPropagation();
                return;
            }
            if (KEY_SELECTS.has(command.name) && command.local) {
                const target = this.selectTarget(command.name);
                if (target === null) {
                    this.setSelection([]);
                } else if (target !== undefined) {
                    event.preventDefault();
                    event.stopPropagation();
                    this.selectAfter(command.name, this.finishEdit(true));
                    return;
                }
            } else if (this.leavesAtEnd(command)) {
                this.setSelection([]);
            } else if (command.enabled || (this.busy() && !command.local)) {
                event.preventDefault();
                event.stopPropagation();
                this.runCommand(command, this.finishEdit(true));
                return;
            }
        }
        if (command && !this.isTyping(event, key)) {
            return;
        }
        event.stopPropagation();
        if (!this.mac && key && this.historyKey(key)) {
            event.preventDefault();
            return;
        }
        if (event.key === 'Escape') {
            event.preventDefault();
            this.closeEditor();
            this.focusRoot();
            return;
        }
        if (event.key !== 'Enter') {
            return;
        }
        const newline = (event.shiftKey || event.altKey) && !event.ctrlKey && !event.metaKey;
        if (newline && (editor.maxLines !== 1)) {
            if (event.altKey) {
                event.preventDefault();
                editor.input.setRangeText('\n', editor.input.selectionStart, editor.input.selectionEnd, 'end');
                this.placeEditor();
            }
            return;
        }
        event.preventDefault();
        if (!newline) {
            this.finishEdit(true);
            if (!this.editor) {
                this.focusRoot();
            }
        }
    }

    finishEdit(commit) {
        const editor = this.editor;
        if (!editor || editor.pending) {
            return null;
        }
        const value = editedText(editor.input.value, editor.maxLines);
        if (!commit || (value === editor.text)) {
            this.closeEditor();
            return null;
        }
        const label = editor.label;
        const box = this.table.boxes.get(editor.id);
        const point = box ? { x: ((box.x + box.w / 2) * this.view.zoom) + this.view.x, y: ((box.y + box.h / 2) * this.view.zoom) + this.view.y } : null;
        const operation = { point };
        const fitted = !editor.template && label?.parentElement?.hasAttribute('data-fit') ? label.parentElement : null;
        const text = value || (this.editableSlots(editor.id).find((x) => x.name === editor.slot)?.placeholder ?? '');
        const measured = label?.hasAttribute('data-size') ? this.labels.measure(label, text) : null;
        const fit = measured ? ceilSize(measured.width, measured.height) : (fitted ? this.fitSize(fitted, { label, text }) : null);
        const fitId = fit ? editor.id : null;
        const call = (number) => this.dotnet.invokeMethodAsync('CommitTextAsync', editor.id, editor.slot, value, editor.startVersion, this.rejections, this.selectionArgument(), number, fit?.width ?? null, fit?.height ?? null);
        if (!this.options.optimistic) {
            editor.pending = true;
            editor.input.readOnly = true;
            editor.input.setAttribute('data-pending', '');
            const entry = {
                saved: new Map(),
                previous: new Map(),
                fitId,
                accepted: () => {
                    if (this.editor === editor) {
                        this.closeEditor();
                    }
                },
                rejected: () => {
                    if (this.editor === editor) {
                        editor.pending = false;
                        editor.input.readOnly = false;
                        editor.input.removeAttribute('data-pending');
                        editor.text = editedText(this.currentText(editor.id, editor.slot, editor.label), editor.maxLines);
                        editor.startVersion = this.table.version;
                        editor.input.focus({ preventScroll: true });
                    }
                },
            };
            this.commit(operation, entry, call);
            return entry;
        }
        if (editor.template) {
            const texts = this.provisionalText(label, value);
            const previous = applyEntry(this.table.boxes, editor.id, { texts: { ...this.table.boxes.get(editor.id)?.texts, [editor.slot]: value } }) ?? new Map();
            this.closeEditor();
            const entry = { saved: new Map(), previous, texts };
            this.commit(operation, entry, call);
            return entry;
        }
        const saved = new Map();
        this.save(saved, label, 'data-label');
        this.save(saved, label, 'data-default');
        this.closeEditor();
        if (label && (value.length === 0)) {
            label.setAttribute('data-label', '');
        } else if (label) {
            label.setAttribute('data-label', value);
            label.removeAttribute('data-default');
        }
        const entry = { saved, previous: new Map(), fitId };
        this.commit(operation, entry, call);
        return entry;
    }

    provisionalText(element, value) {
        const nodes = [...element.childNodes];
        if ((nodes.length !== 1) || (nodes[0].nodeType !== Node.TEXT_NODE)) {
            return [];
        }
        const saved = [[nodes[0], nodes[0].nodeValue]];
        nodes[0].nodeValue = value;
        return saved;
    }

    closeEditor() {
        const editor = this.editor;
        if (!editor) {
            return;
        }
        const focused = document.activeElement === editor.input;
        this.editor = null;
        this.releaseGrasp();
        editor.label?.removeAttribute('data-editing');
        const sink = this.sink;
        sink.classList.remove('mussel-diagram-text-editor');
        sink.removeAttribute('data-pending');
        sink.removeAttribute('aria-label');
        sink.removeAttribute('style');
        sink.value = '';
        sink.placeholder = '';
        this.placeSelectionBar();
        this.syncSink();
        if (focused) {
            this.focusRoot();
        }
    }

    spliceAt(clientPoint, node, exceptId) {
        const elements = document.elementsFromPoint(clientPoint.x, clientPoint.y);
        const hit = elements.find((e) => e.classList?.contains('mussel-diagram-link-hit') && this.canvas.contains(e));
        const id = hit?.closest('.mussel-diagram-link')?.getAttribute('data-id');
        const link = id ? this.table.links.get(id) : null;
        if (!link || (link.source === exceptId) || (link.target === exceptId)) {
            return null;
        }
        const type = this.schema.types.get(node.type);
        const virtual = { ...node, id: '\u0000split', registered: true, connectable: type?.connectable ?? true, whole: type?.whole ?? true, ports: type?.ports };
        this.table.boxes.set(virtual.id, virtual);
        try {
            const candidates = [...(type?.ports ?? []).map((p) => p.id), ...(virtual.whole || !(type?.ports?.length) ? [null] : [])];
            const into = candidates.find((port) => !checkConnection(this.table, this.schema, { element: link.source, port: link.sourcePort ?? null }, { element: virtual.id, port }, link.type, link.id));
            const out = candidates.find((port) => !checkConnection(this.table, this.schema, { element: virtual.id, port }, { element: link.target, port: link.targetPort ?? null }, link.type, link.id));
            return (into !== undefined) && (out !== undefined) ? { linkId: link.id, element: this.element(link.id) } : null;
        } finally {
            this.table.boxes.delete(virtual.id);
        }
    }

    takesData(event) {
        const target = event.target;
        if (event.defaultPrevented || !this.root.contains(target)) {
            return false;
        }
        const kinds = externalKinds(event.dataTransfer?.types);
        const field = this.isSurface(target) ? null : target.closest?.(TEXT_SELECTOR);
        if (field && (!kinds.files || (field.type === 'file'))) {
            return false;
        }
        return kinds.files || kinds.url || (kinds.text && this.options.externalDrop);
    }

    onDragOver(event) {
        const takes = this.takesData(event);
        if (takes) {
            event.preventDefault();
            event.dataTransfer.dropEffect = this.options.externalDrop ? dropEffectOf(event.dataTransfer.effectAllowed) : 'none';
        }
        this.setReceiving(takes && this.options.externalDrop);
    }

    setReceiving(receiving) {
        this.root.classList.toggle('mussel-diagram-receiving', receiving);
    }

    onDrop(event) {
        this.setReceiving(false);
        if (!this.takesData(event)) {
            return;
        }
        event.preventDefault();
        if (!this.options.externalDrop) {
            return;
        }
        const content = externalContent(event.dataTransfer);
        const hit = this.targetAt(this.point(event));
        this.finishEdit(true);
        this.closePicker();
        this.pointerInput = true;
        this.focusRoot();
        this.sendExternal(content, false, this.point(event), hit);
    }

    onPaste(event) {
        const command = this.commandMap.get(commandKey('Ctrl+V'));
        const target = this.root.contains(event.target) ? event.target : document.activeElement;
        if (event.defaultPrevented || !this.root.contains(target) || !command?.usesPasteEvent || !command.enabled || this.picker?.element.contains(target) || this.bar?.element.contains(target) || (!this.isSurface(target) && target?.closest?.(TEXT_SELECTOR))) {
            return;
        }
        event.preventDefault();
        if (this.drag || this.pan || this.pinch || this.external || this.waiting || this.options.picking) {
            return;
        }
        this.runCommand(command, null, this.copies > 0 ? { copying: true } : { ...externalContent(event.clipboardData), html: event.clipboardData.getData('text/html') });
    }

    async takePaste(x, y) {
        let content = this.pasted;
        this.pasted = null;
        if (content?.copying) {
            return null;
        }
        if (!content) {
            try {
                content = await clipboardContent(await navigator.clipboard.read());
            } catch {
                return null;
            }
        }
        const copied = copiedElements(content.html);
        if (copied) {
            const number = ++this.receivedNumber;
            this.received.set(number, copied);
            return [String(number), copied.id];
        }
        if (this.options.externalPaste) {
            this.foldGesture();
            const point = x === null ? this.centerPoint() : { x: (x * this.view.zoom) + this.view.x, y: (y * this.view.zoom) + this.view.y };
            this.sendExternal(content, true, point, this.targetAt(point));
        }
        return [];
    }

    targetAt(point) {
        const rect = this.root.getBoundingClientRect();
        const clientX = point.x + rect.left;
        const clientY = point.y + rect.top;
        const target = this.underCover({ clientX, clientY });
        return target && this.root.contains(target) ? this.pressTarget({ target, clientX, clientY }) : { kind: 'background' };
    }

    writeClipboard(html, text) {
        const write = this.copyWrite ?? openClipboardWrite(['text/html', 'text/plain']);
        this.copyWrite = null;
        write?.resolve({ 'text/html': html, 'text/plain': text });
        return write?.done ?? false;
    }

    copyExport(number) {
        const image = this.takeExport(number);
        const write = openClipboardWrite(['image/png']);
        write?.resolve({ 'image/png': image });
        return write?.done ?? false;
    }

    sendExternal(content, paste, point, hit) {
        const { files, text, url } = content;
        if (!this.dotnet || ((files.length === 0) && !text && !url)) {
            return;
        }
        if (paste) {
            this.arrive();
        } else {
            this.foldGesture();
        }
        const world = this.toWorld(point);
        const group = this.boxAt(world, (box) => (box.kind === 'group') && !box.locked && !box.folded);
        const number = ++this.receivedNumber;
        this.received.set(number, content);
        this.dotnet.invokeMethodAsync(
            'OnExternalDataAsync',
            number,
            paste,
            files.map((file) => file.name),
            files.map((file) => file.size),
            files.map((file) => file.type),
            files.map((file) => file.lastModified),
            Boolean(text),
            url,
            world.x,
            world.y,
            hit.kind === 'background' ? null : hit.id,
            (group ?? (this.table.root?.locked ? null : this.table.root))?.id ?? null
        ).catch(() => { }).then(() => this.received.delete(number));
    }

    readExternal(number, index) {
        const content = this.received.get(number);
        if (!content) {
            throw new Error('The data can be read only until the handler completes.');
        }
        return index === null ? new Blob([content.json ?? content.text]) : content.files[index];
    }

    releaseExternal(number) {
        return this.received.delete(number);
    }

    enterExternal(carry) {
        const type = carry.item ? itemType(carry.item) : this.schema.types.get(carry.typeName);
        if (!this.options.dropEnabled || this.options.picking || this.waiting || this.drag || this.external || !type || type.overlay) {
            return false;
        }
        this.finishEdit(true);
        if (this.editor || this.waiting) {
            return false;
        }
        this.closePicker();
        this.endLinking();
        this.hideReason();
        if (this.placing) {
            this.placing.inside = false;
            this.clearExternalMarks(this.placing);
        }
        this.external = this.newPlacement(carry, type, carry.value ?? null);
        this.watchDrawn(this.external);
        this.root.classList.add('mussel-diagram-dropping');
        this.placeSelectionBar();
        return true;
    }

    newPlacement(carry, type, value) {
        if (type.icon) {
            this.wantIcons([type.icon]);
        }
        return { carry, type, value, startVersion: this.table.version, lines: null, inside: false, point: null, client: null, alt: false, bounds: null, parent: undefined, allowed: false, split: null, snappedX: false, snappedY: false, aims: panAims() };
    }

    moveExternal(event) {
        const external = this.external;
        if (!external) {
            return false;
        }
        external.client = { x: event.clientX, y: event.clientY };
        external.alt = event.altKey;
        const rect = this.root.getBoundingClientRect();
        const under = document.elementFromPoint(event.clientX, event.clientY);
        external.inside = (event.clientX >= rect.left) && (event.clientX <= rect.right) && (event.clientY >= rect.top) && (event.clientY <= rect.bottom) && !!under && this.root.contains(under) && !this.picker?.element.contains(under);
        external.point = { x: event.clientX - rect.left, y: event.clientY - rect.top };
        if (!external.inside) {
            external.aims = panAims();
            this.clearExternalMarks(external);
            return false;
        }
        this.updateExternal(external);
        if (!this.externalFrame) {
            this.externalFrame = requestAnimationFrame(() => this.externalTick());
        }
        return true;
    }

    externalTick() {
        this.externalFrame = 0;
        const external = this.external;
        if (!external?.inside) {
            return;
        }
        const speed = this.aimPan(external.aims, external.point, external.carry.touch ? TOUCH_THRESHOLD : MOUSE_THRESHOLD);
        if ((speed.x !== 0) || (speed.y !== 0)) {
            this.view = { ...this.view, x: this.view.x - speed.x, y: this.view.y - speed.y };
            this.applyView();
            this.scheduleSettle();
            this.updateExternal(external);
            this.externalFrame = requestAnimationFrame(() => this.externalTick());
        }
    }

    updateExternal(external) {
        const type = external.type;
        external.lines ??= this.snapLines(new Set());
        const world = this.toWorld(external.point);
        let x = world.x - (type.w / 2);
        let y = world.y - (type.h / 2);
        const anchor = placementAnchor(type, { x, y, w: type.w, h: type.h });
        const snapX = this.snapAxisOrGrid(external.lines.x, [x, x + (type.w / 2), x + type.w], anchor.x, external.alt);
        const snapY = this.snapAxisOrGrid(external.lines.y, [y, y + (type.h / 2), y + type.h], anchor.y, external.alt);
        x += snapX.delta;
        y += snapY.delta;
        external.attach = type.attachable && !type.group ? this.frameNear(world, type.name, null) : null;
        if (external.attach) {
            x = external.attach.x - (type.w / 2);
            y = external.attach.y - (type.h / 2);
        }
        external.snappedX = !external.attach && (snapX.line !== null);
        external.snappedY = !external.attach && (snapY.line !== null);
        external.bounds = { x, y, w: type.w, h: type.h };
        this.showPlacement(external, world, !type.group && !external.alt && !external.attach);
    }

    showPlacement(external, at, splits) {
        const type = external.type;
        const group = external.attach ? this.table.boxes.get(external.attach.group) : this.boxAt(at, (box) => (box.kind === 'group') && !box.locked && canNestAll(this.schema, type, box));
        const into = group ?? this.table.root;
        const nests = (Boolean(group) || canNestAll(this.schema, type, into)) && (!into || canHold(this.schema, this.table, into, type.item?.roots ?? 1));
        const parent = nests ? (into?.id ?? null) : undefined;
        const full = isFull(this.schema, type, (name) => this.table.countOfType(name));
        external.parent = parent;
        external.allowed = !full && (parent !== undefined);
        external.reason = external.allowed ? null : (full ? 'count' : 'nesting');
        this.clearMarks();
        this.hideStickyReason();
        if (parent) {
            this.mark(this.element(parent), 'data-drop-target');
        }
        const split = external.allowed && splits
            ? this.spliceAt(external.client, { id: '\u0000placed', type: type.name, kind: 'node', ...external.bounds, parent }, null)
            : null;
        this.markSplit(external, split);
        this.setNotAllowed(!external.allowed);
        if (!external.allowed) {
            this.showReason(this.reasonText(external.reason), external.point, true);
        }
        this.drawGuides(external, external.bounds);
        this.drawExternalPreview(external);
    }

    drawExternalPreview(external) {
        const { bounds, type } = external;
        const shape = shapeElement(type, bounds, {});
        const group = svg('g', { class: external.allowed ? 'mussel-diagram-drop-preview' : 'mussel-diagram-drop-preview mussel-diagram-drop-preview-blocked' });
        group.append(shape);
        if (type.icon && (type.headerForm !== 'name-only')) {
            const size = type.group ? (type.headerIcon ?? 24) : null;
            const center = type.headerForm === 'top-center';
            group.append(...iconUses(type, {
                x: center ? bounds.x + ((bounds.w - size) / 2) : bounds.x,
                y: center ? bounds.y - (size / 2) : bounds.y,
                width: size ?? bounds.w,
                height: size ?? bounds.h,
            }));
        }
        this.layers.preview.replaceChildren(group);
    }

    clearExternalMarks(external) {
        this.clearMarks();
        this.hideStickyReason();
        this.setNotAllowed(false);
        this.layers.guides.replaceChildren();
        this.layers.preview.replaceChildren();
        this.markSplit(external, null);
        external.bounds = null;
    }

    dropExternal() {
        if (!this.external) {
            return false;
        }
        const drop = { ...this.external };
        this.leaveExternal();
        return this.commitExternal(drop);
    }

    commitExternal(external) {
        const { inside, allowed, bounds, parent, type, value, attach, reason } = external;
        const splitLinkId = external.split?.linkId ?? null;
        if (!inside || !allowed || !bounds) {
            if (inside && reason) {
                this.showReason(this.reasonText(reason), external.point);
            }
            return false;
        }
        const frame = shapeElement(type, bounds, { class: 'mussel-diagram-place-frame' });
        this.layers.pending.append(frame);
        const operation = { point: external.point };
        if (type.item) {
            this.commit(operation, { saved: new Map(), previous: new Map(), overlays: [frame] }, (number) => this.dotnet.invokeMethodAsync(
                'CommitItemDropAsync', type.item.id, bounds.x, bounds.y, parent, external.startVersion, this.rejections, this.selectionArgument(), number));
            this.focusRoot();
            return true;
        }
        this.commit(operation, { saved: new Map(), previous: new Map(), overlays: [frame], selectNew: true }, (number) => this.dotnet.invokeMethodAsync(
            'CommitDropAsync', type.name, bounds.x, bounds.y, bounds.w, bounds.h, parent, value, splitLinkId, external.startVersion, this.rejections, this.selectionArgument(), number, attach?.side ?? null, attach?.ratio ?? 0));
        this.focusRoot();
        return true;
    }

    leaveExternal() {
        const external = this.external;
        if (!external) {
            return;
        }
        cancelAnimationFrame(this.externalFrame);
        this.externalFrame = 0;
        external.watcher.disconnect();
        this.clearExternalMarks(external);
        this.external = null;
        this.root.classList.remove('mussel-diagram-dropping');
        this.placeSelectionBar();
        this.flushSettle();
    }

    loseExternal() {
        const carry = this.external?.carry;
        this.leaveExternal();
        carry?.source.lost(this);
    }

    async exportDiagram(options) {
        const stored = { blob: null };
        this.exports.set(options.number, stored);
        const result = await this.buildExport(options);
        stored.blob = result.blob;
        return JSON.stringify({ empty: !!result.empty, tooLarge: !!result.tooLarge, missing: result.missing ?? [] });
    }

    takeExport(number) {
        const blob = this.exports.get(number)?.blob ?? new Blob([]);
        this.exports.delete(number);
        return blob;
    }

    dropExport(number) {
        this.exports.delete(number);
    }

    async buildExport(options) {
        const host = document.createElement('div');
        host.style.cssText = 'position:absolute;left:-200000px;top:0;width:10px;height:10px;overflow:hidden;opacity:0;pointer-events:none';
        const clone = this.canvas.cloneNode(true);
        host.append(clone);
        this.root.append(host);
        try {
            const viewport = clone.querySelector(':scope > .mussel-diagram-viewport');
            viewport.removeAttribute('transform');
            cleanExport(clone, options.overlays);
            if (options.ids) {
                keepExported(viewport, new Set(options.ids));
            }
            if (!viewport.querySelector(ELEMENT_SELECTOR)) {
                return { empty: true };
            }
            const area = options.bounds ? exportArea(options.bounds, 0) : exportArea(measureExport(viewport, !!options.ids), options.margin);
            if (options.bounds) {
                cullExport(viewport, area);
            }
            const cache = new Map();
            inlineIcons(clone);
            const missing = await embedImages(clone, cache);
            const background = getComputedStyle(this.root).backgroundColor;
            for (const shape of clone.querySelectorAll('.mussel-diagram-marker > *')) {
                shape.style.setProperty(shape.parentElement.classList.contains('mussel-diagram-marker-open') ? 'stroke' : 'fill', EXPORT_MARKER_COLOR);
            }
            placeBaselines(clone);
            flattenStrokes(clone);
            const read = colorReader();
            const families = inlineStyles(clone, read);
            const fonts = options.fonts ? await embedFonts(families, cache) : '';
            const width = Math.max(1, Math.ceil(area.width));
            const height = Math.max(1, Math.ceil(area.height));
            clone.setAttribute('width', String(width));
            clone.setAttribute('height', String(height));
            clone.setAttribute('viewBox', `0 0 ${width} ${height}`);
            const language = this.root.closest('[lang]')?.getAttribute('lang') ?? '';
            if (language !== '') {
                clone.setAttributeNS(XML_NS, 'xml:lang', language);
            }
            viewport.setAttribute('transform', `translate(${formatNumber(-area.x)},${formatNumber(-area.y)})`);
            const clipped = !!(options.bounds || options.ids);
            if (fonts || clipped) {
                let defs = clone.querySelector(':scope > defs');
                if (!defs) {
                    defs = svg('defs');
                    clone.prepend(defs);
                }
                if (fonts) {
                    const style = svg('style');
                    style.textContent = fonts;
                    defs.prepend(style);
                }
                if (clipped) {
                    const id = `${EXPORT_CLIP}-${this.uid}-${options.number}`;
                    const clip = svg('clipPath', { id });
                    clip.append(svg('rect', { x: formatNumber(area.x), y: formatNumber(area.y), width: formatNumber(area.width), height: formatNumber(area.height) }));
                    defs.append(clip);
                    viewport.setAttribute('clip-path', `url(#${id})`);
                }
            }
            if (options.background) {
                const paint = exportPaint(background, '', read);
                viewport.before(svg('rect', paint.opacity < 1 ? { width, height, fill: paint.value, 'fill-opacity': exportOpacity(paint.opacity) } : { width, height, fill: paint.value }));
            }
            const text = new XMLSerializer().serializeToString(clone);
            if (options.format === 'svg') {
                return { blob: new Blob([text], { type: 'image/svg+xml' }), missing };
            }
            return { ...(await rasterize(text, width, height, options)), missing };
        } finally {
            host.remove();
        }
    }

    dispose() {
        clearTimeout(this.settleTimer);
        this.settleTimer = 0;
        clearTimeout(this.nudge?.timer);
        cancelAnimationFrame(this.frameRequest);
        if (this.glide) {
            this.clearGlide();
        }
        this.endPlacing();
        this.clearHover();
        this.closePicker();
        this.hideReason();
        this.versionObserver.disconnect();
        this.drawnObserver.disconnect();
        this.resizeObserver.disconnect();
        this.disconnectBar();
        this.releaseKeyMenu();
        for (const remove of this.listeners) {
            remove();
        }
        this.labels.dispose();
        this.badges?.dispose();
        this.closeEditor();
        this.sink.remove();
        this.loseExternal();
        controllers.delete(this.root);
        this.stage.style.transform = '';
        this.cover.remove();
        delete this.root.dataset.attached;
        this.scrollBars?.dispose();
        this.scrollBars = null;
        this.refreshOverviews();
    }
}

function itemOf(row) {
    const item = row.getAttribute('data-mussel-item');
    return item ? JSON.parse(item) : null;
}

export class DragSource {
    constructor(element, viewRoot, dotnet) {
        this.element = element;
        this.viewRoot = viewRoot ?? null;
        this.dotnet = dotnet ?? null;
        this.hovered = null;
        this.hoverTimer = 0;
        this.previewNumber = 0;
        this.previewAsked = false;
        this.previewLabels = null;
        this.carry = null;
        this.stop = null;
        this.armed = false;
        this.onDown = (event) => this.down(event);
        this.onTouchMove = (event) => {
            if (this.armed) {
                event.preventDefault();
            }
        };
        element.addEventListener('pointerdown', this.onDown);
        element.addEventListener('touchmove', this.onTouchMove, { passive: false });
        this.onOver = (event) => this.hover(event);
        this.onLeave = () => this.leaveRow();
        if (this.dotnet) {
            element.addEventListener('pointerover', this.onOver);
            element.addEventListener('pointerleave', this.onLeave);
            element.addEventListener('scroll', this.onLeave, { capture: true, passive: true });
        }
        element.dataset.attached = '';
    }

    hover(event) {
        const over = (event.pointerType !== 'touch') && (event.buttons === 0) ? event.target.closest?.('[data-mussel-type], [data-mussel-item]') ?? null : null;
        const row = over?.hasAttribute('data-disabled') ? null : over;
        if (row === this.hovered) {
            return;
        }
        const shown = this.previewAsked;
        this.leaveRow();
        this.hovered = row;
        if (row) {
            this.hoverTimer = setTimeout(() => this.askPreview(row), shown ? PREVIEW_NEXT_DELAY : PREVIEW_DELAY);
        }
    }

    leaveRow() {
        this.hovered = null;
        this.hidePreview();
    }

    askPreview(row) {
        this.previewAsked = true;
        this.previewNumber++;
        this.sendPreview(row.getAttribute('data-mussel-type'), itemOf(row)?.id ?? null);
    }

    hidePreview() {
        clearTimeout(this.hoverTimer);
        if (!this.previewAsked) {
            return;
        }
        this.previewAsked = false;
        this.previewNumber++;
        this.previewLabels?.dispose();
        this.previewLabels = null;
        this.previewHost()?.hidePopover?.();
        this.sendPreview(null, null);
    }

    sendPreview(typeName, itemId) {
        this.dotnet.invokeMethodAsync('ShowPreview', typeName, itemId, this.previewNumber).catch(() => { });
    }

    previewHost() {
        return this.element.querySelector(':scope > .mussel-diagram-palette-preview');
    }

    placePreview(number) {
        const host = this.previewHost();
        if (!host || !this.previewAsked || (number !== this.previewNumber) || !this.hovered?.isConnected) {
            return;
        }
        host.style.visibility = 'hidden';
        host.showPopover?.();
        const canvas = host.querySelector('.mussel-diagram-canvas');
        this.previewLabels?.dispose();
        this.previewLabels = new LabelWriter(canvas);
        const content = canvas.getBBox();
        if ((content.width <= 0) || (content.height <= 0)) {
            return;
        }
        const size = previewSize(content);
        canvas.setAttribute('viewBox', size.viewBox.join(' '));
        const view = host.firstElementChild;
        view.style.width = `${size.width}px`;
        view.style.height = `${size.height}px`;
        const { left, top } = previewPosition(this.element.getBoundingClientRect(), this.hovered.getBoundingClientRect(), { width: host.offsetWidth, height: host.offsetHeight }, window.innerWidth, window.innerHeight);
        host.style.left = `${left}px`;
        host.style.top = `${top}px`;
        host.style.visibility = '';
    }

    down(event) {
        this.hidePreview();
        if (event.button !== 0) {
            return;
        }
        const item = event.target.closest?.('[data-mussel-type], [data-mussel-item]');
        if (!item || !this.element.contains(item) || item.hasAttribute('data-disabled') || (this.viewRoot && !controllers.has(this.viewRoot))) {
            return;
        }
        const touch = event.pointerType === 'touch';
        if (!touch) {
            event.preventDefault();
        }
        const start = { x: event.clientX, y: event.clientY };
        let dragging = false;
        let armed = !touch;
        const press = { timer: 0 };
        if (touch) {
            startLongPress(press, () => {
                armed = true;
                this.armed = true;
                item.setAttribute('data-armed', '');
            });
        }
        const block = (e) => {
            if (armed) {
                e.preventDefault();
            }
        };
        const move = (e) => {
            if (e.pointerId !== event.pointerId) {
                return;
            }
            if ((e.buttons & 1) === 0) {
                cancel();
                return;
            }
            if (!dragging) {
                const distance = Math.hypot(e.clientX - start.x, e.clientY - start.y);
                if (!armed) {
                    if (distance >= TOUCH_THRESHOLD) {
                        end();
                    }
                    return;
                }
                if (distance < (touch ? TOUCH_THRESHOLD : MOUSE_THRESHOLD)) {
                    return;
                }
                dragging = this.lift(item, touch);
                if (!dragging) {
                    end();
                    return;
                }
            }
            this.move(e);
        };
        const up = (e) => {
            if (e.pointerId !== event.pointerId) {
                return;
            }
            if (dragging) {
                this.drop(e);
            } else if (this.viewRoot) {
                controllers.get(this.viewRoot)?.pickPlacing(item.getAttribute('data-mussel-type'), itemOf(item));
            }
            end();
        };
        const cancel = (e) => {
            if (e && (e.pointerId !== undefined) && (e.pointerId !== event.pointerId)) {
                return;
            }
            if (dragging) {
                this.cancel(true);
            }
            end();
        };
        const key = (e) => {
            if (e.key === 'Escape') {
                e.preventDefault();
                cancel();
            }
        };
        const second = (e) => {
            if ((e.pointerType === 'touch') && (e.pointerId !== event.pointerId)) {
                cancel();
            }
        };
        const end = () => {
            clearTimeout(press.timer);
            this.armed = false;
            item.removeAttribute('data-armed');
            if (this.stop === end) {
                this.stop = null;
            }
            window.removeEventListener('pointerdown', second, true);
            window.removeEventListener('pointermove', move);
            window.removeEventListener('pointerup', up);
            window.removeEventListener('pointercancel', cancel);
            window.removeEventListener('keydown', key, true);
            window.removeEventListener('contextmenu', block, true);
        };
        this.stop = end;
        window.addEventListener('pointerdown', second, true);
        window.addEventListener('pointermove', move);
        window.addEventListener('pointerup', up);
        window.addEventListener('pointercancel', cancel);
        window.addEventListener('keydown', key, true);
        if (touch) {
            window.addEventListener('contextmenu', block, true);
        }
    }

    lift(item, touch) {
        const carry = { source: this, row: item, item: itemOf(item), touch, typeName: item.getAttribute('data-mussel-type'), value: item.getAttribute('data-mussel-value'), ghost: null, view: null, refused: null, client: null };
        if (this.viewRoot) {
            const view = controllers.get(this.viewRoot);
            if (!view?.enterExternal(carry)) {
                return false;
            }
            carry.view = view;
        }
        carry.ghost = ghostOf(item);
        this.carry = carry;
        return true;
    }

    move(event) {
        const c = this.carry;
        c.client = { x: event.clientX, y: event.clientY };
        if (!this.viewRoot) {
            const view = viewAt(event.clientX, event.clientY);
            if (view !== (c.view ?? c.refused)) {
                this.leave();
                c.refused = view;
            }
            if (c.refused?.enterExternal(c)) {
                c.view = c.refused;
                c.refused = null;
            }
            c.refused?.setNotAllowed(true);
        } else if (!c.view) {
            const view = controllers.get(this.viewRoot);
            if (view && (viewAt(event.clientX, event.clientY) === view) && view.enterExternal(c)) {
                c.view = view;
            }
        }
        const inside = c.view?.moveExternal(event) ?? false;
        c.ghost.style.left = `${event.clientX}px`;
        c.ghost.style.top = `${event.clientY}px`;
        c.ghost.hidden = inside;
    }

    leave() {
        const c = this.carry;
        c.view?.leaveExternal();
        c.refused?.setNotAllowed(false);
        c.view = null;
        c.refused = null;
    }

    drop(event) {
        this.move(event);
        const c = this.carry;
        const placed = c.view?.dropExternal() ?? false;
        c.view = null;
        this.finish(placed);
    }

    cancel(back) {
        if (this.carry) {
            this.finish(!back);
        }
    }

    finish(remove) {
        const c = this.carry;
        this.leave();
        this.carry = null;
        if (remove) {
            c.ghost.remove();
        } else {
            returnGhost(c.ghost, c.row, c.client);
        }
    }

    lost(view) {
        const c = this.carry;
        if (c?.view === view) {
            c.view = null;
            c.ghost.hidden = false;
        }
    }

    dispose() {
        this.cancel(false);
        this.stop?.();
        this.hidePreview();
        this.element.removeEventListener('pointerover', this.onOver);
        this.element.removeEventListener('pointerleave', this.onLeave);
        this.element.removeEventListener('scroll', this.onLeave, true);
        this.element.removeEventListener('pointerdown', this.onDown);
        this.element.removeEventListener('touchmove', this.onTouchMove);
        delete this.element.dataset.attached;
    }
}

class PaintReader {
    constructor(host, changed) {
        this.probes = new Map();
        this.element = svg('svg', { class: 'mussel-diagram-paints', 'aria-hidden': 'true' });
        this.element.addEventListener('transitionrun', changed);
        host.append(this.element);
    }

    read(style) {
        let probe = this.probes.get(style);
        if (!probe) {
            probe = svg('rect', {});
            probe.style.cssText = style;
            this.element.append(probe);
            this.probes.set(style, probe);
        }
        const values = getComputedStyle(probe);
        const color = (kind) => {
            if (values.getPropertyValue(`--mussel-diagram-shape-${kind}`).trim() === '') {
                return undefined;
            }
            const value = values[kind];
            return (value === 'none') || value.startsWith('url(') || value.startsWith('context-') || (parseColor(value)?.a === 0) ? null : value;
        };
        return { fill: color('fill'), stroke: color('stroke') };
    }

    keep(styles) {
        for (const [style, probe] of this.probes) {
            if (!styles.has(style)) {
                probe.remove();
                this.probes.delete(style);
            }
        }
    }

    dispose() {
        this.element.remove();
    }
}

class ScrollBars {
    constructor(view) {
        this.view = view;
        this.drag = null;
        this.bars = ['x', 'y'].map((axis) => this.create(axis));
        view.root.append(...this.bars.map((bar) => bar.element));
    }

    create(axis) {
        const element = document.createElement('div');
        element.className = 'mussel-diagram-scroll-bar';
        element.dataset.axis = axis;
        element.hidden = true;
        const bar = { element, axis, span: null, style: '' };
        element.addEventListener('pointerdown', (e) => this.down(bar, e));
        element.addEventListener('pointermove', (e) => this.move(bar, e));
        element.addEventListener('lostpointercapture', () => this.end(bar));
        element.addEventListener('mousedown', (e) => e.preventDefault());
        element.addEventListener('dblclick', (e) => e.stopPropagation());
        return bar;
    }

    range(area) {
        const bounds = this.view.options.panBounds;
        return bounds ? { x: bounds.x, y: bounds.y, w: bounds.width, h: bounds.height } : minimapBounds(this.view.pageExtent, area);
    }

    refresh() {
        const { size, options } = this.view;
        const area = this.view.shownArea();
        const range = this.range(area);
        const zoom = size.width / area.w;
        const across = area.w < range.w;
        const down = area.h < range.h;
        for (const bar of this.bars) {
            const horizontal = bar.axis === 'x';
            const track = (horizontal ? size.width : size.height) - (SCROLL_BAR_MARGIN * 2) - (across && down ? SCROLL_BAR_CORNER : 0);
            const held = this.drag?.bar === bar ? this.drag.range : range;
            bar.span = horizontal ? scrollBarSpan(held.x, held.w, area.x, area.w, track, zoom) : scrollBarSpan(held.y, held.h, area.y, area.h, track, zoom);
            const { offset, length } = bar.span ?? { offset: 0, length: 0 };
            const style = bar.span ? `${horizontal ? 'left' : 'top'}:${SCROLL_BAR_MARGIN + offset}px;${horizontal ? 'width' : 'height'}:${length}px` : '';
            if (bar.style !== style) {
                bar.style = style;
                bar.element.style.cssText = style;
                bar.element.hidden = !style;
            }
            bar.element.toggleAttribute('data-pannable', Boolean(options.panEnabled));
        }
    }

    down(bar, event) {
        if ((event.button !== 0) || !bar.span || this.drag) {
            return;
        }
        event.stopPropagation();
        bar.element.setPointerCapture(event.pointerId);
        bar.element.setAttribute('data-dragging', '');
        this.hold(bar, event);
    }

    hold(bar, event) {
        const area = this.view.shownArea();
        this.drag = { bar, pointerId: event.pointerId, x: event.clientX, y: event.clientY, area, range: this.range(area), moved: this.drag?.moved ?? false };
    }

    move(bar, event) {
        const drag = this.drag;
        if ((drag?.bar !== bar) || (event.pointerId !== drag.pointerId)) {
            return;
        }
        event.stopPropagation();
        const area = this.view.shownArea();
        if (!bar.span || (Math.abs(area.w - drag.area.w) > (area.w * 1e-6))) {
            this.hold(bar, event);
            return;
        }
        const within = (value, start, length) => Math.min(Math.max(value, start), start + length);
        drag.moved = true;
        if (bar.axis === 'x') {
            this.view.scrollTo(within(drag.area.x + ((event.clientX - drag.x) * bar.span.scale), drag.range.x, drag.range.w - area.w), null);
        } else {
            this.view.scrollTo(null, within(drag.area.y + ((event.clientY - drag.y) * bar.span.scale), drag.range.y, drag.range.h - area.h));
        }
        this.view.scheduleSettle();
    }

    end(bar) {
        const moved = this.drag?.moved;
        this.drag = null;
        bar.element.removeAttribute('data-dragging');
        if (moved) {
            this.view.settle();
        }
        this.refresh();
    }

    dispose() {
        this.drag = null;
        for (const bar of this.bars) {
            bar.element.remove();
        }
    }
}

class Minimap {
    constructor(element, viewRoot) {
        this.element = element;
        this.viewRoot = viewRoot;
        this.canvas = element.querySelector('canvas');
        this.content = document.createElement('canvas');
        this.size = { width: 0, height: 0 };
        this.transform = null;
        this.drawn = null;
        this.drag = null;
        this.frame = 0;
        this.theme = null;
        this.own = new Map();
        this.themePaints = new PaintReader(element, () => this.refresh());
        this.ownPaints = new PaintReader(viewRoot, () => this.refresh());
        this.listeners = [
            ['pointerdown', (e) => this.down(e)],
            ['pointermove', (e) => this.move(e)],
            ['pointerleave', () => element.removeAttribute('data-over')],
            ['lostpointercapture', () => this.end()],
            ['mousedown', (e) => e.preventDefault()],
            ['wheel', (e) => this.wheel(e), { passive: false }],
        ];
        for (const [type, handler, options] of this.listeners) {
            this.canvas.addEventListener(type, handler, options);
        }
        this.resizeObserver = new ResizeObserver(([entry]) => {
            this.size = { width: entry.contentRect.width, height: entry.contentRect.height };
            this.refresh();
        });
        this.resizeObserver.observe(this.canvas);
        pushTo(minimaps, viewRoot, this);
        element.dataset.attached = '';
    }

    refresh() {
        this.theme = null;
        this.own.clear();
        this.drawn = null;
        this.requestFrame();
    }

    requestFrame() {
        if (!this.frame) {
            this.frame = requestAnimationFrame(() => this.render());
        }
    }

    render() {
        this.frame = 0;
        const view = controllers.get(this.viewRoot);
        const { width, height } = this.size;
        const ratio = window.devicePixelRatio || 1;
        this.element.toggleAttribute('data-pannable', Boolean(view?.options.panEnabled));
        for (const canvas of [this.canvas, this.content]) {
            if ((canvas.width !== Math.round(width * ratio)) || (canvas.height !== Math.round(height * ratio))) {
                canvas.width = Math.round(width * ratio);
                canvas.height = Math.round(height * ratio);
                this.drawn = null;
            }
        }
        const context = this.canvas.getContext('2d');
        context.clearRect(0, 0, this.canvas.width, this.canvas.height);
        this.transform = view ? this.drag?.transform ?? fitMinimap(minimapBounds(view.pageExtent, view.shownArea()), width, height) : null;
        if (!this.transform) {
            return;
        }
        const { zoom, x, y } = this.transform;
        const state = [view.table.version, view.schema, view.selection, zoom, x, y];
        if (!this.drawn || state.some((value, i) => value !== this.drawn[i])) {
            this.drawn = state;
            this.drawBoxes(view, ratio);
        }
        context.drawImage(this.content, 0, 0);
        this.drawView(context, view.shownArea(), ratio);
    }

    readTheme() {
        const paint = (fill, stroke) => this.themePaints.read(`--mussel-diagram-shape-fill: var(--mussel-diagram-${fill});--mussel-diagram-shape-stroke: var(--mussel-diagram-${stroke});`);
        return {
            node: paint('minimap-node-fill', 'minimap-node-stroke'),
            group: paint('minimap-group-fill', 'minimap-group-stroke'),
            view: paint('minimap-cover-color', 'minimap-frame-color'),
            selection: paint('selection-color', 'selection-color').fill,
        };
    }

    drawBoxes(view, ratio) {
        this.theme ??= this.readTheme();
        const context = this.content.getContext('2d');
        context.clearRect(0, 0, this.content.width, this.content.height);
        context.lineWidth = Math.max(1, Math.round(ratio));
        const system = matchMedia('(forced-colors: active)').matches;
        const styles = new Set();
        for (const kind of ['group', 'overlay', 'node']) {
            for (const box of view.table.boxes.values()) {
                if (box.kind !== kind) {
                    continue;
                }
                const type = view.schema.types.get(box.type);
                const style = system ? '' : `${type?.pictured ? '' : type?.style ?? ''}${box.style ?? ''}`;
                styles.add(style);
                if (!this.own.has(style)) {
                    this.own.set(style, this.ownPaints.read(style));
                }
                const paint = minimapPaint(this.own.get(style), kind === 'node' ? this.theme.node : this.theme.group);
                if (view.selection.has(box.id)) {
                    paint.fill = kind === 'node' ? this.theme.selection : paint.fill;
                    paint.stroke = this.theme.selection;
                }
                this.drawBox(context, this.pixels(box, ratio), paint);
            }
        }
        this.ownPaints.keep(styles);
    }

    pixels(box, ratio) {
        const { zoom, x, y } = this.transform;
        const left = Math.round(((box.x * zoom) + x) * ratio);
        const top = Math.round(((box.y * zoom) + y) * ratio);
        return {
            x: left,
            y: top,
            w: Math.max(Math.round(ratio), Math.round((((box.x + box.w) * zoom) + x) * ratio) - left),
            h: Math.max(Math.round(ratio), Math.round((((box.y + box.h) * zoom) + y) * ratio) - top),
        };
    }

    drawBox(context, { x, y, w, h }, paint) {
        const line = context.lineWidth;
        if (paint.fill) {
            context.fillStyle = paint.fill;
            context.fillRect(x, y, w, h);
        }
        if (paint.stroke && (Math.min(w, h) > line * 2)) {
            context.strokeStyle = paint.stroke;
            context.strokeRect(x + (line / 2), y + (line / 2), w - line, h - line);
        }
    }

    drawView(context, area, ratio) {
        const { x, y, w, h } = this.pixels(area, ratio);
        const { fill, stroke } = this.theme.view;
        if (fill) {
            context.beginPath();
            context.rect(0, 0, this.canvas.width, this.canvas.height);
            context.rect(x, y, w, h);
            context.fillStyle = fill;
            context.fill('evenodd');
        }
        if (stroke) {
            context.lineWidth = Math.max(1, Math.round(MINIMAP_FRAME * ratio));
            context.strokeStyle = stroke;
            context.strokeRect(x, y, w, h);
        }
    }

    pannable() {
        const view = controllers.get(this.viewRoot);
        return this.transform && view?.options.panEnabled ? view : null;
    }

    toWorld(event) {
        const rect = this.canvas.getBoundingClientRect();
        const { zoom, x, y } = this.transform;
        return { x: (event.clientX - rect.left - x) / zoom, y: (event.clientY - rect.top - y) / zoom };
    }

    down(event) {
        const view = this.pannable();
        if (!view || this.drag || (event.button !== 0)) {
            return;
        }
        const point = this.toWorld(event);
        const area = view.shownArea();
        const center = contains(area, point) ? centerOf(area) : point;
        this.drag = { pointerId: event.pointerId, transform: this.transform, dx: center.x - point.x, dy: center.y - point.y, moved: false };
        this.canvas.setPointerCapture(event.pointerId);
        this.element.setAttribute('data-dragging', '');
        if (center === point) {
            this.pan(view, point);
        }
    }

    move(event) {
        const view = this.pannable();
        if (!this.drag) {
            this.element.toggleAttribute('data-over', Boolean(view) && contains(view.shownArea(), this.toWorld(event)));
        } else if (view && (event.pointerId === this.drag.pointerId)) {
            this.pan(view, this.toWorld(event));
        }
    }

    pan(view, point) {
        this.drag.moved = true;
        view.centerAt(point.x + this.drag.dx, point.y + this.drag.dy);
        view.scheduleSettle();
    }

    end() {
        if (this.drag?.moved) {
            controllers.get(this.viewRoot)?.settle();
        }
        this.drag = null;
        this.element.removeAttribute('data-dragging');
        this.requestFrame();
    }

    wheel(event) {
        const view = controllers.get(this.viewRoot);
        if (!view?.options.zoomEnabled || !view.takesWheel()) {
            return;
        }
        event.preventDefault();
        view.zoomBy(Math.exp(-wheelDelta(event, this.size.height).y * WHEEL_ZOOM_RATE), view.centerPoint());
        view.scheduleSettle();
    }

    dispose() {
        cancelAnimationFrame(this.frame);
        this.resizeObserver.disconnect();
        for (const [type, handler] of this.listeners) {
            this.canvas.removeEventListener(type, handler);
        }
        this.themePaints.dispose();
        this.ownPaints.dispose();
        minimaps.set(this.viewRoot, minimaps.get(this.viewRoot).filter((x) => x !== this));
        for (const name of ['data-attached', 'data-pannable', 'data-over', 'data-dragging']) {
            this.element.removeAttribute(name);
        }
    }
}

export function attach(root, dotnet, options, table, schema) {
    return new DiagramController(root, dotnet, options, table, schema);
}

export function attachSource(element, viewRoot, dotnet) {
    return new DragSource(element, viewRoot, dotnet);
}

export function attachMinimap(element, viewRoot) {
    return new Minimap(element, viewRoot);
}
