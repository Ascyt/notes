// The color of each user who edits a file live: full saturation and value, the hue worked out from the user's id, so a user always has the
// same one, on every page.
//
//   userColors.set(element, userId);       // gives the element the color (--remote-color), and one for text on it (--remote-text)
//   userColors.selectionClass(userId);     // the classes that shade a selection in the color
(function () {
    const hueOf = (userId: string) => TextOperation.hash(userId) % 360;

    // Relative luminance (WCAG) of the color of full saturation and value with the hue
    function isDark(hue: number): boolean {
        const channel = (n: number) => {
            const k = (n + hue / 60) % 6;
            const value = 1 - Math.max(0, Math.min(k, 4 - k, 1));
            return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
        };
        const luminance = 0.2126 * channel(5) + 0.7152 * channel(3) + 0.0722 * channel(1);
        return luminance < 0.18;
    }

    const madeHues = new Set<number>();
    let styleSheet: HTMLStyleElement | null = null;

    window.userColors = {
        // (Black or white for the text, whichever can be read: the blues and purples are dark at full value)
        set(element, userId) {
            const hue = hueOf(userId);
            element.style.setProperty('--remote-color', `hsl(${hue} 100% 50%)`);
            element.style.setProperty('--remote-text', isDark(hue) ? '#fff' : '#000');
        },
        // A class of its own for each color, as the editors only take classes: one rule per hue, made when first needed
        selectionClass(userId) {
            const hue = hueOf(userId);
            if (!madeHues.has(hue)) {
                madeHues.add(hue);
                styleSheet ??= document.head.appendChild(document.createElement('style'));
                styleSheet.append(`.remote-selection-${hue} { background-color: hsl(${hue} 100% 50% / 0.25); }\n`);
            }
            return `remote-selection remote-selection-${hue}`;
        }
    };
})();
