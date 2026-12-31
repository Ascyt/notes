// Buttons that are there but can't be used right now are never just greyed out: they say why, and while they work they show a spinner.
//
//   setButtonDisabled(button, 'Select something first.')   greys it out and shows the reason on hover, and in a toast when it is clicked
//   setButtonDisabled(button, null)                         makes it usable again
//   setButtonBusy(button, true)                             replaces its icon with a spinner (and it can't be used) until false
//   setButtonBusyUntilLeaving(button)                       the same, for what leads to another page (or loads this one again)
//   setSwitchBusy(box, true)                                a switch that is saved at once: a spinner after its label, until false
//
// Everything that waits for the server shows that it does (docs/development/principles.md, 13): with these, or with whileBusy below. The button
// that sends a form does it by itself.
//
// This works for buttons that carry their label in `data-label` (and, if disabled from the start, the reason in `data-disabled-reason`),
// like those of the toolbar: the label is the tooltip as long as there is no reason. The spinner takes the place of the icon where the
// button is made with <button-icon>; any other gets one before its text.
//
// The buttons stay clickable as far as the browser is concerned, but do nothing (see below): a real `disabled` attribute would stop some
// browsers from showing the tooltip, and silences mouse events.
//
// What does have the `disabled` attribute (a box, a switch) has the reason in `data-disabled-reason` of what is around it, such as its row.

function makeSpinner(classes: string): HTMLElement {
    const spinner = document.createElement('span');
    spinner.className = 'spinner-border spinner-border-sm ' + classes;
    spinner.setAttribute('aria-hidden', 'true');
    return spinner;
}

function refreshButton(button: HTMLElement): void {
    const reason = button.dataset.disabledReason || '';
    const busy = button.dataset.busy === 'true';
    const label = button.dataset.label || '';

    button.setAttribute('aria-disabled', String(reason !== '' || busy));
    button.classList.toggle('is-disabled', reason !== '');
    button.title = reason !== '' ? (label !== '' ? label + ': ' + reason : reason) : label;

    const icon = button.querySelector('.btn-icon');
    let spinner = button.querySelector('.btn-spinner');
    if (busy && !spinner) {
        spinner = makeSpinner('btn-spinner me-1');
        button.prepend(spinner);
    }
    if (icon)
        icon.classList.toggle('d-none', busy);
    if (spinner)
        spinner.classList.toggle('d-none', !busy);
}

window.setButtonDisabled = function (button, reason) {
    button.dataset.disabledReason = reason || '';
    refreshButton(button);
};

window.setButtonBusy = function (button, busy) {
    button.dataset.busy = String(Boolean(busy));
    refreshButton(button);
};

window.setButtonBusyUntilLeaving = function (button) {
    const stop = () => setButtonBusy(button, false);
    setButtonBusy(button, true);
    // The page may stay after all, if the browser asks because of something unsaved. It doesn't tell what the answer was, so the button can be
    // used again as soon as it asks. (Added last, this runs after what makes it ask)
    window.addEventListener('beforeunload', e => { if (e.defaultPrevented) stop(); }, { once: true });
    // Or it is shown again as it was left, by the browser's Back
    window.addEventListener('pageshow', stop, { once: true });
};

window.setSwitchBusy = function (box, busy) {
    box.disabled = busy;
    const label = box.labels![0];
    label.querySelector('.switch-spinner')?.remove();
    if (busy)
        label.append(makeSpinner('switch-spinner ms-2'));
};

// (On the window, so that a script that sends the form itself, or keeps it from being sent, comes first)
window.addEventListener('submit', function (e) {
    if (!e.defaultPrevented && e.submitter)
        setButtonBusyUntilLeaving(e.submitter);
});

// A button that leads to settings is green where anything is set, as the server makes it (ToolbarButtons.ToneOfSettings)
window.showSettingsInUse = function (button, isInUse) {
    button.classList.toggle('text-success', isInUse);
    button.classList.toggle('text-body', !isInUse);
};

// Something long that the page waits for (renaming, preparing an archive) shows that it is working, and the page asks before it is left
// meanwhile, as its answer would be lost. With blockPage, the page is covered until it is done (_BusyOverlay), with what is going on:
//
//   const response = await whileBusy(() => fetch(…), { blockPage: true, message: texts.renaming });
//
// It returns what the work returns (and throws what it throws). Leaving the page afterwards (to show the result) asks nothing, as long as
// nothing else is still running. The work is given the cover, to show how far it got in place of the spinner. Work that is a storage operation
// has it followed, by its id (live.newId, or what the server answered): the cover then shows it as the server tells it, with the part of it
// that runs now, and Cancel for whoever may cancel it. Without the list of operations (nobody is logged in), that does nothing.
//
//   await whileBusy(async cover => { cover.follow(id); … }, { blockPage: true, message: texts.renaming });
//
// What else is known of how far it got (a WorkStatus of the server) is shown with cover.show(status), until the operation is told of.
(function () {
    let running = 0;
    let blocking = 0;
    let followed: string | null = null;
    let known: WorkStatus | null = null; // what it was shown with cover.show
    let message = '';

    const part = (name: string) => document.getElementById('busy-overlay-' + name)!;

    function showOverlay(newMessage: string): void {
        const overlay = document.getElementById('busy-overlay');
        if (!overlay)
            return;
        message = newMessage;
        followed = known = null;
        showWork(null);
        showPart(undefined);
        showCancel(undefined);
        overlay.hidden = blocking === 0;
        if (blocking > 0)
            overlay.focus(); // so that Enter doesn't press the button that started it again
    }

    // What it does and its bar, in place of the spinner; null: the spinner again
    function showWork(status: WorkStatus | null, title = ''): void {
        part('message').textContent = message || title;
        part('spinner').hidden = status !== null;
        part('work').hidden = status === null;
        if (status !== null)
            showStatus(part('progress'), status, part('detail'));
    }

    // The part of it that runs now (an archived directory being zipped for a move), with its own steps
    function showPart(operation: RunningOperation | undefined): void {
        part('part').hidden = operation === undefined;
        if (operation === undefined)
            return;
        part('part-title').textContent = operation.title + ' ' + decodeURIComponent(operation.directory);
        showStatus(part('part-progress'), operation.status, part('part-detail'));
    }

    function showCancel(operation: RunningOperation | undefined): void {
        part('actions').hidden = !operation?.canCancel;
        if (operation?.canCancel)
            runningOperations!.showCancel(part('cancel') as HTMLButtonElement, operation);
    }

    function showFollowed(): void {
        if (followed === null)
            return;
        // (None while it isn't told of yet, and once it is over: then its answer comes)
        const operation = window.runningOperations?.find(followed);
        if (operation)
            showWork(operation.status, operation.title);
        else if (known)
            showWork(known);
        showPart(operation && runningOperations!.partsOf(operation.id)[0]);
        showCancel(operation);
    }

    const cover: BusyCover = {
        show(status) {
            known = status;
            // (What the server tells of the operation says more)
            if (followed === null || !window.runningOperations?.find(followed))
                showWork(status);
        },
        follow(id) {
            followed = id;
            showFollowed();
        }
    };
    const noCover: BusyCover = { show() { }, follow() { } };

    document.addEventListener('DOMContentLoaded', function () {
        window.runningOperations?.onChange(showFollowed);
        onClickOf('busy-overlay-cancel', function () {
            if (followed !== null)
                void window.runningOperations?.cancel(followed);
        });
    });

    window.whileBusy = async function <T>(work: (cover: BusyCover) => Promise<T> | T, options?: BusyOptions): Promise<T> {
        const { blockPage = false, message = '' } = options || {};
        running++;
        if (blockPage) {
            blocking++;
            showOverlay(message);
        }
        try {
            return await work(blockPage && document.getElementById('busy-overlay') ? cover : noCover);
        } finally {
            running--;
            if (blockPage) {
                blocking--;
                showOverlay('');
            }
        }
    };

    window.isBusy = () => running > 0;

    window.addEventListener('beforeunload', function (e) {
        if (running > 0)
            e.preventDefault();
    });

    // While the page is covered, its shortcuts do nothing either (this runs before those of shortcuts.ts, which listen on the document).
    // What is shown above the cover (data-above-busy-overlay: the dialog for a password that what runs needs) still gets its keys.
    window.addEventListener('keydown', function (e) {
        if (blocking === 0 || (e.target instanceof Element && e.target.closest('[data-above-busy-overlay]'))
            || document.querySelector('[data-above-busy-overlay].show'))
            return;
        e.stopImmediatePropagation();
        // (The cover's Cancel is all that Tab gets to, and Enter and Space press it)
        const cancel = document.getElementById('busy-overlay-cancel');
        if (cancel && document.activeElement === cancel && (e.key === 'Enter' || e.key === ' '))
            return;
        e.preventDefault();
        if (e.key === 'Tab')
            cancel?.focus(); // (does nothing while it isn't shown)
    }, true);
})();

// An address (or a part of one) as it is read, without its %-escapes. One that isn't escaped properly ("/100%.md", typed or written into a
// note) stays as it is: the server finds its entry by that as well, where decodeURIComponent would throw.
window.decodeAddress = function (address) {
    try {
        return decodeURIComponent(address);
    } catch {
        return address;
    }
};

// Whether an address of this site (a path, "/…") is the app's own rather than one of the entries: its first name is one the app takes at
// the root (the layout's app-root-names, such as "_" for /_/Login). Names are compared ignoring case, as the server does.
window.isAppAddress = function (pathname) {
    const names = (document.querySelector<HTMLMetaElement>('meta[name="app-root-names"]')?.content || '').toLowerCase().split(' ');
    const first = decodeAddress(pathname.split('/')[1] || '').toLowerCase();
    return first !== '' && names.includes(first);
};

// Runs the function when the element with that id is clicked, if the page has one. The scripts of the page attach their buttons with
// it (there are no inline handlers: the policy of the site doesn't run them), also those that come later in the page than the script.
window.onClickOf = function (id, handler) {
    const attach = () => document.getElementById(id)?.addEventListener('click', () => handler());
    if (document.readyState === 'loading')
        document.addEventListener('DOMContentLoaded', attach);
    else
        attach();
};

// An image or video with data-hidden-on-error is hidden if it can't be loaded (what is behind it shows instead). Errors of what is
// loaded don't bubble, so they are caught on their way down; and this script is in the head, so none comes before it.
document.addEventListener('error', function (e) {
    if (e.target instanceof HTMLElement && e.target.hasAttribute('data-hidden-on-error'))
        e.target.hidden = true;
}, true);

(function () {
    let dismissReason: (() => void) | null = null;

    // A phone has no tooltips, so a tap says it too. (Again and again on the same button: still one message)
    function sayReason(reason: string | undefined): void {
        if (!reason)
            return;
        dismissReason?.();
        dismissReason = notify(reason, 'info');
    }

    // What can be used within something that can't: the link to a locked entry in its row
    function isUsable(target: Element, around: Element): boolean {
        const control = target.closest('a, button, input, select, textarea, label');
        return control !== null && control !== around && around.contains(control)
            && !(control instanceof HTMLLabelElement && control.control?.matches(':disabled'));
    }

    document.addEventListener('click', function (e) {
        if (!(e.target instanceof Element))
            return;
        // Swallows every click on such a button before anything else (listeners, shortcuts) gets to see it
        const button = e.target.closest<HTMLElement>('[aria-disabled="true"]');
        if (button) {
            e.preventDefault();
            e.stopImmediatePropagation();
            sayReason(button.dataset.disabledReason);
            return;
        }
        // (A control with the disabled attribute gets no clicks: what is around it does)
        const around = e.target.closest<HTMLElement>('[data-disabled-reason]:not([data-disabled-reason=""])');
        if (around && !isUsable(e.target, around))
            sayReason(around.dataset.disabledReason);
    }, true);
})();

// The buttons made by the server start out in the state their data attributes describe
document.addEventListener('DOMContentLoaded', function () {
    for (const button of document.querySelectorAll<HTMLElement>('[data-label]'))
        refreshButton(button);
});

// So do those of what is fetched later (dialogs.ts, HTMX)
document.addEventListener('htmx:load', function (e) {
    const loaded = e.target as HTMLElement;
    for (const button of [loaded, ...loaded.querySelectorAll<HTMLElement>('[data-label]')])
        if (button.matches('[data-label]'))
            refreshButton(button);
});

// What HTMX fetches has a spinner in its place until then (_LoadingExtra), which mustn't go on turning when it can't be fetched
for (const [event, isLoading] of [['htmx:beforeRequest', true], ['htmx:responseError', false], ['htmx:sendError', false]] as const)
    document.addEventListener(event, function (e) {
        const extra = (e.target as Element).querySelector('.loading-extra');
        extra?.querySelector<HTMLElement>('[data-loading]')!.toggleAttribute('hidden', !isLoading);
        extra?.querySelector<HTMLElement>('[data-not-loaded]')!.toggleAttribute('hidden', isLoading);
    });

// The heights of the parts that stay at the top of the screen (site.scss), as they change: the navbar's menu opens on a phone
document.addEventListener('DOMContentLoaded', function () {
    const parts: Record<string, Element | null> = {
        '--site-header-height': document.getElementById('site-header'),
        '--breadcrumb-height': document.querySelector('.sticky-breadcrumb'),
        '--toolbar-height': document.querySelector('.toolbar')
    };
    const observer = new ResizeObserver(function () {
        for (const [property, element] of Object.entries(parts))
            if (element)
                // Not offsetHeight: rounded to whole pixels, it leaves a gap of a fraction of one (on a scaled screen) the page shows through
                document.documentElement.style.setProperty(property, element.getBoundingClientRect().height + 'px');
    });
    for (const element of Object.values(parts))
        if (element)
            observer.observe(element, { box: 'border-box' }); // with the scrollbar of the toolbar, which comes and goes
});

// A dialog that opens has the focus itself (Bootstrap gives it), which is all it takes for the arrow keys to scroll it where the dialog is what
// scrolls. In one with `scrollable` (ModalTagHelper) the body scrolls instead, so it gets the focus. Fields that a dialog's script focuses once
// it is shown come after this, and win. Also after a click on the frame of the dialog, which gives the focus back to it.
document.addEventListener('focusin', function (e) {
    if (!(e.target instanceof Element && e.target.matches('.modal')))
        return;
    const body = e.target.querySelector<HTMLElement>('.modal-dialog-scrollable .modal-body');
    if (body) {
        body.tabIndex = -1;
        body.focus({ preventScroll: true });
    }
});

// The texts a script shows (messages, tooltips) come from the texts class of its component, which its view writes into a
// <script type="application/json"> block (<script-texts>, see ScriptTextsTagHelper). A text with parts that change has them in braces,
// which fillIn puts in:
//
//   const texts = textsOf('upload-texts');
//   notify(fillIn(texts.uploaded, { count: 3 }));
window.textsOf = function (id) {
    const block = document.getElementById(id);
    return block ? JSON.parse(block.textContent!) : {};
};

window.fillIn = function (text, values) {
    return String(text).replace(/\{(\w+)\}/g, (whole, name) => name in values ? String(values[name]) : whole);
};

// Shows how far long work got (a WorkStatus of the server) on its bar: how much of its step is done, an hourglass in place of the bar while it
// waits (the tooltip says for what), or a spinner for a step of which nothing can be counted. With an element for the text, that says it in
// words (describeProgress).
window.showStatus = function (bar, status, detail) {
    const texts = textsOf('progress-texts');
    const kind = status.isWaiting ? 'waiting' : status.fraction === null ? 'working' : 'counted';

    // The hourglass or spinner goes right before the bar. (Only made where it is another one than before: a spinner goes on turning.)
    let mark = bar.previousElementSibling as HTMLElement | null;
    if (!mark?.dataset.progressMark)
        mark = null;
    if (mark?.dataset.progressMark !== kind) {
        mark?.remove();
        mark = null;
        if (kind !== 'counted') {
            mark = document.createElement(kind === 'waiting' ? 'i' : 'span');
            mark.className = kind === 'waiting' ? 'fa-solid fa-hourglass-half text-secondary pending-mark'
                : 'spinner-border spinner-border-sm text-secondary working-mark';
            mark.dataset.progressMark = kind;
            bar.before(mark);
        }
    }
    if (mark) {
        mark.title = kind === 'working' ? describeProgress(status)
            : status.waitingFor ? fillIn(texts.pendingFor, { operation: status.waitingFor })
            : status.phase === 'inUse' ? texts.inUse : texts.pending;
        mark.setAttribute('aria-label', mark.title);
    }
    // (Not the hidden attribute: the bars are flex boxes, which their class shows whatever it says)
    bar.style.display = kind === 'counted' ? '' : 'none';

    const percent = percentOf(status.fraction ?? 0);
    bar.setAttribute('aria-valuenow', String(percent));
    bar.querySelector<HTMLElement>('.progress-bar')!.style.width = percent + '%';
    if (detail)
        detail.textContent = describeProgress(status);
};

const percentOf = (fraction: number) => Math.round(Math.min(1, Math.max(0, fraction)) * 100);

// A size in bytes as people read it: "1.2 MiB"
window.formatSize = function (bytes) {
    const units = ['B', 'KiB', 'MiB', 'GiB', 'TiB'];
    let i = 0;
    while (bytes >= 1024 && i < units.length - 1) {
        bytes /= 1024;
        i++;
    }
    return (i === 0 ? bytes : bytes.toFixed(1)) + ' ' + units[i];
};

// What long work is doing, in words, for the text under its bar (a WorkStatus of the server): "Step 2 of 5: Writing the archive: 12 of 340
// files, 1.2 of 40.0 MiB (35%)", or what it waits for. '' for none.
window.describeProgress = function (status) {
    if (!status || !status.phase)
        return '';
    const texts = textsOf('progress-texts');
    if (status.isWaiting)
        return status.waitingFor ? fillIn(texts.waitingFor, { operation: status.waitingFor }) : texts[status.phase] || status.phase;
    const phase = texts[status.phase] || status.phase;
    const counts = [];
    if (status.totalFiles > 0)
        counts.push(fillIn(status.phase === 'unzipping' ? texts.entries : texts.files, { done: status.files, total: status.totalFiles }));
    if (status.totalBytes > 0)
        counts.push(fillIn(texts.bytes, { done: formatSize(status.bytes), total: formatSize(status.totalBytes) }));
    let text = counts.length === 0 ? phase : fillIn(texts.withCounts, { phase, counts: counts.join(', ') });
    if (status.fraction !== null)
        text = fillIn(texts.withPercent, { text, percent: fillIn(texts.percent, { percent: percentOf(status.fraction) }) });
    return status.steps > 1 ? fillIn(texts.withStep, { step: status.step, steps: status.steps, text }) : text;
};

// The number of its step alone ("3/5"), where there is little room (next to the bar in a listing). '' while it waits, or has only one.
window.describeStep = function (status) {
    return !status || status.isWaiting || status.steps <= 1 ? ''
        : fillIn(textsOf('progress-texts').shortStep, { step: status.step, steps: status.steps });
};
