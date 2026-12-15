// The themes: light, dark, and midnight, which is dark on black. Bootstrap does the styling: it follows the `data-bs-theme` attribute of
// <html>, which it only knows light and dark for. So midnight is dark there too, and `data-app-theme` has the theme itself, for the styles
// that make the difference (site.scss).
//
// The theme is the option `theme` (page-options.ts): where nothing sets it, that of the system, which keeps being followed until a theme
// is chosen. Choosing one saves it as a local preference; where the configuration or the address sets the theme, the button is disabled.
//
//   getTheme()       'light', 'dark' or 'midnight'
//   chooseTheme(t)   shows the theme, and saves it
//   showTheme(t)     shows the theme without saving it
//
// A `themechange` event is fired on window whenever the theme is applied, for what has to follow it by itself (e.g. Monaco, see editor.ts).
// This script is loaded in the head, so the theme is set before the page is first painted.
(function () {
    const optionTheme = () => pageOptions.value('theme') as Theme;

    function applyTheme(theme: Theme): void {
        document.documentElement.setAttribute('data-bs-theme', theme === 'light' ? 'light' : 'dark');
        document.documentElement.setAttribute('data-app-theme', theme);
        markInMenu(theme);
        window.dispatchEvent(new CustomEvent('themechange', { detail: theme }));
    }

    const menuItems = () => document.querySelectorAll<HTMLElement>('#theme-menu [data-theme-choice]');

    function markInMenu(theme: Theme): void {
        for (const item of menuItems()) {
            const isShown = item.dataset.themeChoice === theme;
            item.classList.toggle('active', isShown);
            item.setAttribute('aria-pressed', String(isShown));
        }
    }

    window.getTheme = () => document.documentElement.getAttribute('data-app-theme') as Theme;

    // For a while only, e.g. to print in the light theme: the choice that is kept stays as it was
    window.showTheme = applyTheme;

    window.chooseTheme = function (theme) {
        if (pageOptions.disabledReason('theme') !== null)
            return;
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
        const disabledReason = pageOptions.disabledReason('theme');
        setButtonDisabled(button, disabledReason);
        markInMenu(window.getTheme()); // now that the menu exists

        // The arrow keys open the menu too, which a disabled button doesn't stop by itself
        button.addEventListener('show.bs.dropdown', function (e) {
            if (disabledReason !== null)
                e.preventDefault();
        });
        for (const item of menuItems())
            item.addEventListener('click', () => window.chooseTheme(item.dataset.themeChoice as Theme));
    });
})();
