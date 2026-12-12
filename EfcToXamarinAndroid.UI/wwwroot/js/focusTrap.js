// Basic drawer focus management (tier-3): remember the element focused
// before the drawer opens and restore it on close.
let remembered = null;

export function rememberActive() {
    remembered = document.activeElement;
}

export function restoreActive() {
    if (remembered && typeof remembered.focus === 'function') {
        remembered.focus();
    }
    remembered = null;
}
