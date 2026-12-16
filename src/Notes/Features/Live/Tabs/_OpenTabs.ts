// The open tabs (_OpenTabs.cshtml): the button in the navbar (#open-tabs-button) opens the dialog (_OpenTabsModal.cshtml), whose list is
// fetched again whenever the server tells that it changed (the live message 'openTabs', see OpenTabsLiveUpdates). An admin sees every user's
// tabs, in a group per user that can be collapsed; anyone else only their own, without the group. Each card says which entry the tab has open (with a pencil while it edits it live),
// when it was opened and last changed something, and its IP address once that is clicked (or while Right Ctrl is held); × closes the tab (the
// hub's CloseTab), this one too. The button shows how many tabs there are while Right Ctrl is held, and for a moment when that changes.
// An admin locks or unlocks a user who isn't an admin at their group (the hub's SetUserLocked); the user's own pages mark it next to their
// name and tell them, with the way to load the page again as it is for them now. Who else has the entry of the page open is in a card at the
// bottom ("Also here", "Editing here"), and who else has the entries of a directory open next to them in its listing.
//
// A tab closed from another one is told so (the message 'tabClosed'): its connection ends for good, and it is covered by a notice with the way
// to load it again.
(function () {
    // What the script uses of what the server tells (TabsOfUser in OpenTabsForPages.cs)
    interface TabsOfUser {
        isLocked: boolean;
        tabs: unknown[];
    }

    const texts = textsOf('open-tabs-texts');
    const viewerIsAdmin = document.getElementById('open-tabs-texts')!.dataset.admin === 'true';
    const timeFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'short', timeStyle: 'short' });
    const list = () => document.getElementById('open-tabs-list'); // of the dialog, while it is open
    let users: TabsOfUser[] = [];
    // What the viewer chose, kept while the list is fetched again
    const collapsed = new Set<string>();
    const revealed = new Set<string>();

    // What the server doesn't know of the list: which tab is this one, how the browser writes times, and what the viewer chose
    function complete(): void {
        for (const time of list()?.querySelectorAll('time') ?? [])
            time.textContent = timeFormat.format(new Date(time.dateTime));
        for (const card of list()?.querySelectorAll<HTMLElement>('.open-tab') ?? []) {
            card.querySelector<HTMLElement>('.open-tab-this')!.hidden = card.dataset.page !== live.pageId;
            card.querySelector('.open-tab-ip')!.classList.toggle('revealed', revealed.has(card.dataset.page!));
        }
        for (const group of list()?.querySelectorAll<HTMLElement>('.open-tabs-user') ?? []) {
            const isCollapsed = collapsed.has(group.dataset.user!);
            const toggle = group.querySelector('.open-tabs-toggle')!;
            toggle.setAttribute('aria-expanded', String(!isCollapsed));
            toggle.querySelector('i')!.className = 'fa-solid ' + (isCollapsed ? 'fa-chevron-right' : 'fa-chevron-down');
            // (d-none, not hidden: Bootstrap's d-flex would show it anyway)
            const cards = group.querySelector('.open-tabs-cards')!;
            cards.classList.toggle('d-none', isCollapsed);
            cards.classList.toggle('d-flex', !isCollapsed);
        }
    }

    function onClickInList(e: Event): void {
        if (!(e.target instanceof Element))
            return;
        const button = e.target.closest('button');
        const card = e.target.closest<HTMLElement>('.open-tab');
        const userId = e.target.closest<HTMLElement>('[data-user]')?.dataset.user;
        if (card && e.target.closest('.open-tab-ip'))
            revealed.add(card.dataset.page!);
        else if (card && button?.matches('.open-tab-close'))
            void closeTab(userId!, card.dataset.page!, button);
        else if (button?.matches('.open-tabs-toggle')) {
            if (!collapsed.delete(userId!))
                collapsed.add(userId!);
        } else if (button?.matches('.open-tabs-lock'))
            void setLocked(userId!, button.dataset.locked !== 'true', button);
        else
            return;
        complete();
    }

    async function closeTab(userId: string, page: string, button: HTMLButtonElement): Promise<void> {
        button.disabled = true;
        try {
            const answer = await live.invoke<{ ok: boolean }>('CloseTab', userId, page);
            if (!answer.ok)
                notify(texts.closeFailed, 'danger');
        } catch {
            notify(texts.closeFailed, 'danger');
        }
        button.disabled = false;
    }

    // (The list comes again once it is done, with the user as they are now)
    async function setLocked(userId: string, locked: boolean, button: HTMLButtonElement): Promise<void> {
        button.disabled = true;
        try {
            const answer = await live.invoke<{ ok: boolean; kept: boolean }>('SetUserLocked', userId, locked);
            if (!answer.ok)
                notify(texts.lockFailed, 'danger');
            else if (!answer.kept)
                notify(texts.notKept, 'warning', { sticky: true });
        } catch {
            notify(texts.lockFailed, 'danger');
        }
        button.disabled = false;
    }

    // Whether this user is locked, as the page was loaded with it (the mark next to their name), and told when an admin changes it. Only
    // someone who isn't an admin can be locked, and they are told only their own user
    const lockedBadge = document.getElementById('user-locked-badge');
    let ownLocked = lockedBadge ? !lockedBadge.hidden : false;
    let dismissLockNotice: (() => void) | null = null;

    function showOwnLock(): void {
        if (viewerIsAdmin || users.length === 0 || users[0].isLocked === ownLocked)
            return;
        ownLocked = users[0].isLocked;
        if (lockedBadge)
            lockedBadge.hidden = !ownLocked;
        // What the page offers was decided before: loading it again shows it as it is for them now
        dismissLockNotice?.();
        dismissLockNotice = notify(ownLocked ? texts.youWereLocked : texts.youWereUnlocked, ownLocked ? 'warning' : 'success', {
            sticky: true,
            action: { text: texts.reloadToSee, onClick: () => window.location.reload() }
        });
    }

    // How many tabs the viewer can see, in the button instead of its icon while Right Ctrl is held, and for a moment when it changes
    const button = document.getElementById('open-tabs-button');
    const count = button?.querySelector<HTMLElement>('.open-tabs-count');
    let shownCount: number | null = null;
    let countTimer: number | undefined;

    function showCount(): void {
        const total = users.reduce((sum, user) => sum + user.tabs.length, 0);
        if (!button || !count || total === shownCount)
            return;
        const isFirst = shownCount === null;
        shownCount = total;
        count.textContent = String(total);
        // Smaller the more digits, so it stays inside the button
        count.dataset.digits = String(Math.min(String(total).length, 4));
        if (isFirst)
            return;
        button.classList.add('open-tabs-count-shown');
        clearTimeout(countTimer);
        countTimer = window.setTimeout(() => button.classList.remove('open-tabs-count-shown'), 1200);
    }

    live.on('openTabs', function (data) {
        users = data as TabsOfUser[];
        if (list())
            htmx.trigger(list()!, 'notes:refresh');
        showCount();
        showOwnLock();
    });

    // Who else has an entry of this directory open (or, for a folder, anything inside it), next to it in the listing: a few names, a pencil at
    // those who edit, and the rest as "+n", all of them in the tooltip. Not in a view of an earlier state, whose entries aren't those of now
    interface EntryViewer {
        userId: string;
        name: string;
        editing: boolean;
    }

    interface ViewersOfEntry {
        entry: string;
        users: EntryViewer[];
    }

    const NAMES_SHOWN = 3;
    const query = new URLSearchParams(window.location.search);
    const isEarlierState = query.has('before') || query.has('commit');

    function viewersMark(users: EntryViewer[]): HTMLElement {
        const mark = document.createElement('span');
        mark.className = 'entry-viewers';
        mark.title = fillIn(texts.openBy, {
            names: users.map(user => user.editing ? fillIn(texts.editingName, { name: user.name }) : user.name).join(', ')
        });
        for (const user of users.slice(0, NAMES_SHOWN)) {
            const badge = document.createElement('span');
            badge.className = 'badge rounded-pill entry-viewer';
            if (user.editing)
                badge.innerHTML = '<i class="fa-solid fa-pencil fa-xs"></i> ';
            badge.append(user.name);
            mark.appendChild(badge);
        }
        if (users.length > NAMES_SHOWN) {
            const more = document.createElement('span');
            more.className = 'badge rounded-pill entry-viewer';
            more.textContent = fillIn(texts.moreUsers, { count: String(users.length - NAMES_SHOWN) });
            mark.appendChild(more);
        }
        return mark;
    }

    // Who else has this entry open, in a card of the stack at the bottom: "Also here" for those who look at it, and "Editing here" for those
    // who edit it live. Not in the editor of a file, whose own card ("Also editing", FileView.ts) has those who edit
    const isEditorPage = document.getElementById('file-editor-options') !== null;
    const hereCard = document.createElement('div');
    hereCard.className = 'floating-card card shadow entry-here';
    hereCard.hidden = true;
    const hereBody = document.createElement('div');
    hereBody.className = 'card-body d-flex flex-column gap-1 py-2 px-3';
    hereCard.appendChild(hereBody);
    document.getElementById('floating-cards')?.append(hereCard);

    function hereLine(icon: string, label: string, users: EntryViewer[]): HTMLElement {
        const line = document.createElement('div');
        line.className = 'd-flex align-items-center flex-wrap gap-2';
        const mark = document.createElement('i');
        mark.className = `fa-solid ${icon} text-secondary`;
        const text = document.createElement('span');
        text.className = 'text-secondary';
        text.textContent = label;
        const names = document.createElement('span');
        names.textContent = users.map(user => user.name).join(', ');
        line.append(mark, text, names);
        return line;
    }

    function showHere(here: EntryViewer[]): void {
        const editing = isEditorPage ? [] : here.filter(user => user.editing);
        // (Who edits is only in one of the cards)
        const looking = here.filter(user => !user.editing);
        const lines: HTMLElement[] = [];
        if (looking.length > 0)
            lines.push(hereLine('fa-eye', texts.alsoHere, looking));
        if (editing.length > 0)
            lines.push(hereLine('fa-pencil', texts.editingHere, editing));
        hereBody.replaceChildren(...lines);
        hereCard.hidden = lines.length === 0;
    }

    live.on('entryViewers', function (data) {
        if (isEarlierState)
            return;
        const { here, entries } = data as { here: EntryViewer[]; entries: ViewersOfEntry[] };
        showHere(here);
        const viewers = new Map(entries.map(entry => [entry.entry, entry.users]));
        document.querySelectorAll('.entry-viewers').forEach(mark => mark.remove());
        // The rows of the table and the tiles of the media, by the name at the end of their path
        for (const row of document.querySelectorAll<HTMLElement>('.entry-row[data-path]')) {
            const users = viewers.get(row.dataset.path!.split('/').pop()!);
            if (!users)
                continue;
            const place = row.querySelector('.media-caption') ?? row.querySelector('td:last-child');
            place?.appendChild(viewersMark(users));
        }
    });

    // Closed from another tab: nothing more is sent or received, and the page can't be used until it is loaded again
    live.on('tabClosed', function () {
        live.stop();
        if (document.querySelector('.tab-closed-overlay'))
            return;
        const cover = document.createElement('div');
        cover.className = 'tab-closed-overlay';
        cover.setAttribute('role', 'alert');
        const icon = document.createElement('i');
        icon.className = 'fa-solid fa-window-restore fa-2x text-secondary';
        const message = document.createElement('p');
        message.className = 'fs-5 mb-0';
        message.textContent = texts.closedByAnother;
        const reload = document.createElement('a');
        reload.className = 'btn btn-primary';
        reload.href = window.location.href;
        reload.textContent = texts.reload;
        cover.append(icon, message, reload);
        document.title = texts.closedTitle;
        for (const element of document.body.children)
            (element as HTMLElement).inert = true;
        (document.activeElement as HTMLElement | null)?.blur();
        document.body.appendChild(cover);
        reload.focus();
    });

    onClickOf('open-tabs-button', () => void openDialog('open-tabs', {
        button: button!,
        prepare: function (dialog) {
            complete();
            dialog.addEventListener('click', onClickInList);
            dialog.addEventListener('htmx:load', complete);
        }
    }));
})();
