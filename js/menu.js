export function focusMenu(selector) {
    let tries = 20;
    const run = () => {
        const item = document.querySelector(selector);
        if (item) {
            item.focus({ preventScroll: true });
        } else if (tries-- > 0) {
            setTimeout(run, 16);
        }
    };
    run();
}
