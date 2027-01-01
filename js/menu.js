export function focusMenu(selector) {
    let tries = 200;
    const run = () => {
        const item = document.querySelector(selector);
        item?.focus({ preventScroll: true });
        if ((!item || (document.activeElement !== item)) && (tries-- > 0)) {
            setTimeout(run, 16);
        }
    };
    run();
}
