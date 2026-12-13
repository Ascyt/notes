// Light and dark mode. Bootstrap does the styling: it follows the `data-bs-theme` attribute of <html>.
//
// The theme is the option `theme` (page-options.ts): where nothing sets it, that of the system, which keeps being followed until the theme
// is toggled for the first time. Toggling saves the choice as a preference of this browser; where the configuration or the address sets the
// theme, the button is disabled.
//
//   getTheme()      'light' or 'dark'
//   toggleTheme()   switches to the other one, and saves it
//   showTheme(t)    shows 'light' or 'dark' without saving it
//
// A `themechange` event is fired on window whenever the theme is applied, for what has to follow it by itself (e.g. Monaco, see editor.ts).
// This script is loaded in the head, so the theme is set before the page is first painted.
(function () {
    const optionTheme = () => pageOptions.value('theme') as Theme;

    function applyTheme(theme: Theme): void {
        document.documentElement.setAttribute('data-bs-theme', theme);

        // The button says what it does, not what is shown
        const button = document.getElementById('theme-toggle');
        if (button) {
            const label = (theme === 'dark' ? button.dataset.labelDark : button.dataset.labelLight) ?? '';
            button.dataset.label = label;
            button.setAttribute('aria-label', label);
            setButtonDisabled(button, pageOptions.disabledReason('theme'));
        }

        window.dispatchEvent(new CustomEvent('themechange', { detail: theme }));
    }

    window.getTheme = function () {
        return document.documentElement.getAttribute('data-bs-theme') === 'dark' ? 'dark' : 'light';
    };

    // For a while only, e.g. to print in the light theme: the choice that is kept stays as it was
    window.showTheme = applyTheme;

    window.toggleTheme = function () {
        if (pageOptions.disabledReason('theme') !== null)
            return;
        const theme = window.getTheme() === 'dark' ? 'light' : 'dark';
        pageOptions.save({ theme });
        applyTheme(theme);
    };

    applyTheme(optionTheme());

    // Where the theme is left to the system, it stays the one shown
    pageOptions.onInferredChange('theme', () => applyTheme(optionTheme()));

    document.addEventListener('DOMContentLoaded', function () {
        const button = document.getElementById('theme-toggle');
        if (!button)
            return;
        applyTheme(window.getTheme()); // sets the label now that the button exists
        button.addEventListener('click', window.toggleTheme);
    });
})();
