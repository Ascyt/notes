// The page answers an address that a redirect led on from (_RedirectNotice.cshtml): the address bar shows the target's address instead,
// keeping the part after #, so that reloading, bookmarking and the page's own requests use the target. The message is _Toasts.ts's.
(function () {
    const notice = document.getElementById('redirect-notice');
    if (notice)
        history.replaceState(history.state, '', notice.dataset.address! + location.hash);
})();
