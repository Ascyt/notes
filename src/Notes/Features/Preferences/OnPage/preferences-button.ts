// The button in the toolbar that leads to the preferences of the entry has the color of settings that are in use also if they are only set in
// this browser, which the server doesn't know (docs/usage/organizing.md, The settings of an entry).
(function () {
    const button = document.getElementById('preferences-button');
    if (!button)
        return;
    const isInUseInAccount = button.classList.contains('text-success');

    function show(): void {
        const block = localPreferences.blockOf(pageOptions.entryPath) ?? {};
        // (To inherit is what happens anyway. While the user has disabled their preferences, only what counts even then does here)
        const setsSomething = Object.entries(block).some(([name, value]) => name === 'inherit' ? value === false : pageOptions.localCounts(name));
        showSettingsInUse(button!, isInUseInAccount || setsSomething);
    }

    show();
    window.addEventListener('localpreferenceschange', show);
    // (Changed in another tab, or in a peek)
    window.addEventListener('storage', show);
})();
