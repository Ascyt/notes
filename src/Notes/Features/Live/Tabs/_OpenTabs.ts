// The open tabs (_OpenTabs.cshtml): the button in the navbar (#open-tabs-button) opens the dialog, which the server keeps up to date over the
// live connection (the message 'openTabs', see OpenTabsLiveUpdates). An admin sees every user's tabs, in a group per user that can be
// collapsed; anyone else only their own, without the group. Each card says which entry the tab has open (with a pencil while it edits it live),
// when it was opened and last changed something, and its IP address once that is clicked (or while Right Ctrl is held); × closes the tab (the
// hub's CloseTab), this one too. The button shows how many tabs there are while Right Ctrl is held, and for a moment when that changes.
// An admin locks or unlocks a user who isn't an admin at their group (the hub's SetUserLocked); the user's own pages mark it next to their
// name and tell them, with the way to load the page again as it is for them now. Who else has the entry of the page open is in a card at the
// bottom ("Also here", "Editing here"), and who else has the entries of a directory open next to them in its listing.
//
// A tab closed from another one is told so (the message 'tabClosed'): its connection ends for good, and it is covered by a notice with the way
// to load it again.
(function () {
    interface OpenTab {
        page: string;
        entry: string;
        opened: string | null;
        lastChange: string | null;
        editing: boolean;
        ip: string | null;
    }

    interface TabsOfUser {
        userId: string;
        name: string;
        isAdmin: boolean;
        isLocked: boolean;
        tabs: OpenTab[];
    }

    const modal = document.getElementById('open-tabs-modal')!;
    const list = document.getElementById('open-tabs-list')!;
    const texts = textsOf('open-tabs-texts');
    const viewerIsAdmin = modal.dataset.admin === 'true';
    const timeFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'short', timeStyle: 'short' });
    let open = false;
    let users: TabsOfUser[] = [];
    // What the viewer chose, kept while the list is drawn anew
    const collapsed = new Set<string>();
    const revealed = new Set<string>();

    const formatTime = (at: string | null) => at ? timeFormat.format(new Date(at)) : '';

    function cardOf(user: TabsOfUser, tab: OpenTab): HTMLElement {
        const card = document.createElement('div');
        card.className = 'card open-tab';
        card.dataset.page = tab.page;
        const body = document.createElement('div');
        body.className = 'card-body d-flex align-items-start gap-2 py-2 px-3';
        const info = document.createElement('div');
        info.className = 'flex-grow-1 open-tab-info';

        // Which entry it has open (the address it named), and whether it is this tab
        const head = document.createElement('div');
        head.className = 'd-flex align-items-center gap-2';
        const link = document.createElement('a');
        link.href = tab.entry;
        link.className = 'text-truncate open-tab-entry';
        link.textContent = decodeURIComponent(tab.entry);
        head.appendChild(link);
        if (tab.editing) {
            const badge = document.createElement('span');
            badge.className = 'badge text-bg-secondary open-tab-editing';
            badge.title = texts.editing;
            badge.setAttribute('aria-label', texts.editing);
            badge.innerHTML = '<i class="fa-solid fa-pencil"></i>';
            head.appendChild(badge);
        }
        if (tab.page === live.pageId) {
            const badge = document.createElement('span');
            badge.className = 'badge text-bg-primary open-tab-this';
            badge.textContent = texts.thisTab;
            head.appendChild(badge);
        }

        const when = document.createElement('div');
        when.className = 'small text-secondary';
        const opened = tab.opened ? fillIn(texts.opened, { time: formatTime(tab.opened) }) : '';
        const changed = tab.lastChange ? fillIn(texts.lastChange, { time: formatTime(tab.lastChange) }) : texts.noChange;
        when.textContent = [opened, changed].filter(Boolean).join(' · ');

        // Shown once asked for: an address says where someone is
        const ip = document.createElement('div');
        ip.className = 'small text-secondary open-tab-ip';
        ip.classList.toggle('revealed', revealed.has(tab.page));
        const hint = document.createElement('span');
        hint.className = 'open-tab-ip-hint';
        hint.textContent = texts.showIp;
        const value = document.createElement('span');
        value.className = 'open-tab-ip-value';
        value.textContent = fillIn(texts.ip, { ip: tab.ip || texts.unknownIp });
        ip.append(hint, value);
        ip.addEventListener('click', () => {
            revealed.add(tab.page);
            ip.classList.add('revealed');
        });

        info.append(head, when, ip);
        const close = document.createElement('button');
        close.type = 'button';
        close.className = 'btn btn-sm btn-outline-danger open-tab-close';
        close.title = texts.closeTab;
        close.setAttribute('aria-label', texts.closeTab);
        close.innerHTML = '<i class="fa-solid fa-xmark"></i>';
        close.addEventListener('click', () => void closeTab(user, tab, close));
        body.append(info, close);
        card.appendChild(body);
        return card;
    }

    // A user's tabs under their name, which collapses them (admins only)
    function groupOf(user: TabsOfUser): HTMLElement {
        const group = document.createElement('section');
        group.className = 'open-tabs-user';
        group.dataset.user = user.userId;
        const isCollapsed = collapsed.has(user.userId);

        const head = document.createElement('div');
        head.className = 'd-flex align-items-center gap-2 mb-2';
        const toggle = document.createElement('button');
        toggle.type = 'button';
        toggle.className = 'btn btn-link p-0 text-body text-decoration-none d-flex align-items-center gap-2 fw-semibold';
        toggle.setAttribute('aria-expanded', String(!isCollapsed));
        const chevron = document.createElement('i');
        chevron.className = 'fa-solid ' + (isCollapsed ? 'fa-chevron-right' : 'fa-chevron-down');
        const name = document.createElement('span');
        name.textContent = `${user.name} (${user.tabs.length})`;
        toggle.append(chevron, name);
        head.appendChild(toggle);
        if (user.isAdmin) {
            const badge = document.createElement('span');
            badge.className = 'badge text-bg-secondary';
            badge.textContent = texts.admin;
            head.appendChild(badge);
        } else {
            // Admins can't be locked
            if (user.isLocked) {
                const badge = document.createElement('span');
                badge.className = 'badge text-bg-warning';
                badge.innerHTML = '<i class="fa-solid fa-lock"></i> ';
                badge.append(texts.locked);
                head.appendChild(badge);
            }
            const lock = document.createElement('button');
            lock.type = 'button';
            lock.className = 'btn btn-sm ms-auto ' + (user.isLocked ? 'btn-outline-secondary' : 'btn-outline-warning');
            lock.title = user.isLocked ? texts.unlockTitle : texts.lockTitle;
            lock.innerHTML = `<i class="fa-solid ${user.isLocked ? 'fa-lock-open' : 'fa-lock'}"></i> `;
            lock.append(user.isLocked ? texts.unlock : texts.lock);
            lock.addEventListener('click', () => void setLocked(user, !user.isLocked, lock));
            head.appendChild(lock);
        }

        // (d-none, not hidden: Bootstrap's d-flex would show it anyway)
        const cards = document.createElement('div');
        cards.className = 'flex-column gap-2 ' + (isCollapsed ? 'd-none' : 'd-flex');
        cards.append(...user.tabs.map(tab => cardOf(user, tab)));
        toggle.addEventListener('click', () => {
            if (collapsed.has(user.userId))
                collapsed.delete(user.userId);
            else
                collapsed.add(user.userId);
            show();
        });
        group.append(head, cards);
        return group;
    }

    async function closeTab(user: TabsOfUser, tab: OpenTab, button: HTMLButtonElement): Promise<void> {
        button.disabled = true;
        try {
            const answer = await live.invoke<{ ok: boolean }>('CloseTab', user.userId, tab.page);
            if (!answer.ok)
                notify(texts.closeFailed, 'danger');
        } catch {
            notify(texts.closeFailed, 'danger');
        }
        button.disabled = false;
    }

    // (The list comes again once it is done, with the user as they are now)
    async function setLocked(user: TabsOfUser, locked: boolean, button: HTMLButtonElement): Promise<void> {
        button.disabled = true;
        try {
            const answer = await live.invoke<{ ok: boolean; kept: boolean }>('SetUserLocked', user.userId, locked);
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

    function show(): void {
        if (!open)
            return;
        // Anyone but an admin sees only their own tabs, so the group would say nothing
        if (!viewerIsAdmin)
            list.replaceChildren(...users.flatMap(user => user.tabs.map(tab => cardOf(user, tab))));
        else
            list.replaceChildren(...users.map(groupOf));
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
        show();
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
        // Logging out still works from here (the navbar's form, with its antiforgery token)
        const logout = document.querySelector<HTMLFormElement>('form[data-logout-form]')?.cloneNode(true) as HTMLFormElement | undefined;
        if (logout) {
            logout.querySelectorAll('[key]').forEach(element => element.removeAttribute('key'));
            cover.appendChild(logout);
        }
        document.title = texts.closedTitle;
        for (const element of document.body.children)
            (element as HTMLElement).inert = true;
        (document.activeElement as HTMLElement | null)?.blur();
        document.body.appendChild(cover);
        reload.focus();
    });

    onClickOf('open-tabs-button', function () {
        bootstrap.Modal.getOrCreateInstance(modal).show();
    });
    modal.addEventListener('show.bs.modal', function () {
        open = true;
        show();
    });
    modal.addEventListener('hidden.bs.modal', function () {
        open = false;
    });
})();
