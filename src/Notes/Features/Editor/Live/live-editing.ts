// Editing a file live, with auto-save (LiveDocuments.cs, docs/development/live-connection.md "Editing live"): each change made here is sent
// to the server over the live connection as it is made, and everyone's changes come back in the order the server applied them, this page's
// own too (which confirms them). One change is on its way at a time; what is typed meanwhile waits and is sent as one when it is confirmed.
// Changes of others that come in meanwhile are merged with what is on its way and waiting (TextOperation.transform), as the server merges
// this page's with theirs, so all pages end with the same text.
//
// The page gives the view it edits in (the code editor or the simple view):
//
//   const session = new LiveEditing(view, { onStateChange, onClosed });
//   session.start(textAsLastSaved);      // joins; what was changed here before is merged with what the server has, and sent
//   session.localChange(operation);      // after each change made here (not one that applyRemote made)
//   await session.saveNow();             // Ctrl+S: once all is confirmed, the server writes the whole file now (throws why it couldn't)
//   session.stop();
//
// A lost connection loses nothing: once the page is connected again it joins again, is told what it missed, and sends again what wasn't
// confirmed (the server applies each change once). A change of the server that added or removed lines says the hash of the text it made
// (as does Ctrl+S); a text here that differs from it (which shouldn't happen) is replaced by the server's.

interface LiveEditingView {
    // The text as it is shown (line breaks as \n)
    getText(): string;
    // Applies a change that didn't come from here
    applyRemote(operation: TextOperation): void;
}

// joining: asking the server; saved: all of it is confirmed; saving: changes are on their way; offline: the connection is lost, with
// changes not yet confirmed; closed: it can't be edited live (any more)
type LiveEditingState = 'joining' | 'saved' | 'saving' | 'offline' | 'closed';

interface LiveEditingEvents {
    onStateChange(state: LiveEditingState): void;
    // It can't be edited live (any more): why
    onClosed(text: string): void;
}

interface LiveDocumentEdit {
    version: number;
    ops: TextStep[];
    page: string | null;
    seq: number;
    // Only for a change that added or removed lines (the server goes through the whole text then anyway)
    hash: number | null;
}

interface LiveJoinAnswer {
    ok: boolean;
    text?: string;
    reason?: string;
    version?: number;
    lastSeq?: number;
    edits?: LiveDocumentEdit[];
    hash?: number;
}

class LiveEditing {
    // The one that is running: the server's messages go to it
    private static active: LiveEditing | null = null;
    private static listening = false;

    private isActive = false;
    private isJoining = false;
    private serverVersion = -1;
    private serverText = '';        // the text as of serverVersion: what the server has confirmed
    private inFlight: { operation: TextOperation; seq: number } | null = null;
    private waiting: TextOperation | null = null;
    private seq = 0;                // the number of this page's last change (it stays when the page connects again)
    private early: LiveDocumentEdit[] = []; // changes that came in while it was joining
    private state: LiveEditingState = 'joining';
    private whenSaved: Array<() => void> = [];

    constructor(private readonly view: LiveEditingView, private readonly events: LiveEditingEvents) {
        if (!LiveEditing.listening) {
            LiveEditing.listening = true;
            live.on('documentEdit', data => LiveEditing.active?.received(data as LiveDocumentEdit));
            live.on('documentClosed', data => LiveEditing.active?.close((data as { text: string }).text));
            live.onConnected(() => void LiveEditing.active?.join(false));
            live.onDisconnected(() => LiveEditing.active?.updateState());
        }
    }

    // Whether changes made here aren't confirmed yet
    hasPending(): boolean {
        return this.inFlight !== null || this.waiting !== null;
    }

    // What the server has confirmed (for the page's Save, once it stops)
    confirmedText(): string {
        return this.serverText;
    }

    start(textAsLastSaved: string): void {
        LiveEditing.active = this;
        this.isActive = true;
        this.serverText = textAsLastSaved;
        this.serverVersion = -1;
        this.setState('joining');
        if (live.isConnected())
            void this.join(true);
    }

    // Waits until everything changed here is confirmed, then has the server write the file now, and checks that it wrote what is shown
    async saveNow(): Promise<void> {
        if (!this.isActive)
            throw new Error('');
        if (this.state !== 'saved')
            await new Promise<void>(resolve => this.whenSaved.push(resolve));
        if (!this.isActive)
            throw new Error('');
        const answer = await live.invoke<{ ok: boolean; text?: string; version?: number; hash?: number }>('SaveDocumentNow');
        if (!answer.ok)
            throw new Error(answer.text || '');
        // Written as of a version this page has: what it wrote must be what the page has then
        if (answer.version === this.serverVersion && !this.hasPending()
            && (answer.hash !== TextOperation.hash(this.serverText) || this.view.getText() !== this.serverText))
            void this.join(true);
    }

    stop(): void {
        if (!this.isActive)
            return;
        this.isActive = false;
        if (LiveEditing.active === this)
            LiveEditing.active = null;
        if (live.isConnected())
            void live.invoke('LeaveDocument').catch(() => { });
    }

    localChange(operation: TextOperation): void {
        // (Until it joined, what is typed is taken in by the join: it compares the text with what the page last saved)
        if (!this.isActive || this.isJoining || this.serverVersion < 0 || operation.isNoop())
            return;
        if (this.inFlight === null) {
            this.inFlight = { operation, seq: ++this.seq };
            void this.send();
        } else
            this.waiting = this.waiting === null ? operation : this.waiting.compose(operation);
        this.updateState();
    }

    // ---- Joining

    // From the start (whole: the server's whole text, merged with what was changed here), or again after the connection was lost (only what
    // was missed, if the server still knows it)
    private async join(whole: boolean): Promise<void> {
        if (!this.isActive || this.isJoining)
            return;
        this.isJoining = true;
        this.early = [];
        this.setState('joining');
        let answer: LiveJoinAnswer;
        try {
            answer = await live.invoke<LiveJoinAnswer>('JoinDocument', whole || this.serverVersion < 0 ? null : this.serverVersion);
        } catch {
            // Lost again: joined once it is back
            this.isJoining = false;
            this.updateState();
            return;
        }
        this.isJoining = false;
        if (!this.isActive)
            return;
        if (!answer.ok) {
            this.close(answer.text || '');
            return;
        }

        if (answer.edits) {
            for (const edit of answer.edits)
                this.received(edit);
        } else
            this.takeWholeText(answer.text!, answer.version!, answer.lastSeq!);

        for (const edit of this.early.sort((a, b) => a.version - b.version))
            this.received(edit);
        this.early = [];
        // What is on its way and wasn't confirmed is sent again (the server applies it once)
        if (this.inFlight !== null)
            void this.send();
        this.updateState();
    }

    // The server's text, merged with what was changed here since what it last confirmed (or the page was loaded)
    private takeWholeText(text: string, version: number, lastSeq: number): void {
        let base = this.serverText;
        // What was on its way did arrive: it is part of the server's text
        if (this.inFlight !== null && this.inFlight.seq <= lastSeq)
            base = this.inFlight.operation.apply(base);
        const here = TextOperation.between(base, this.view.getText());
        const there = TextOperation.between(base, text);
        const [hereAfter, thereAfter] = TextOperation.transform(here, there);
        if (!thereAfter.isNoop())
            this.view.applyRemote(thereAfter);
        this.serverText = text;
        this.serverVersion = version;
        this.seq = Math.max(this.seq, lastSeq);
        this.inFlight = null;
        this.waiting = null;
        if (!hereAfter.isNoop()) {
            this.inFlight = { operation: hereAfter, seq: ++this.seq };
            void this.send();
        }
    }

    // ---- Sending

    private async send(): Promise<void> {
        const sending = this.inFlight;
        if (sending === null || this.isJoining || !live.isConnected())
            return;
        let answer: { ok: boolean; reason?: string; text?: string };
        try {
            answer = await live.invoke('EditDocument', sending.seq, this.serverVersion, sending.operation.steps);
        } catch {
            // Lost: sent again once it is back (join)
            this.updateState();
            return;
        }
        if (answer.ok || !this.isActive)
            return;
        if (answer.reason === 'rejoin')
            void this.join(true);
        else
            this.close(answer.text || '');
    }

    // ---- What the server sends

    private received(edit: LiveDocumentEdit): void {
        if (!this.isActive)
            return;
        if (this.isJoining) {
            this.early.push(edit);
            return;
        }
        if (edit.version <= this.serverVersion)
            return;
        if (edit.version !== this.serverVersion + 1) {
            // One was missed (it shouldn't be): everything is asked for again
            void this.join(true);
            return;
        }

        const operation = TextOperation.fromSteps(edit.ops);
        try {
            this.serverText = operation.apply(this.serverText);
        } catch {
            void this.join(true);
            return;
        }
        this.serverVersion = edit.version;
        if (edit.hash !== null && TextOperation.hash(this.serverText) !== edit.hash) {
            void this.join(true);
            return;
        }

        if (this.inFlight !== null && edit.page === live.pageId && edit.seq === this.inFlight.seq) {
            // Confirmed: what waited goes next
            this.inFlight = null;
            if (this.waiting !== null) {
                this.inFlight = { operation: this.waiting, seq: ++this.seq };
                this.waiting = null;
                void this.send();
            }
        } else {
            let theirs = operation;
            if (this.inFlight !== null)
                [this.inFlight.operation, theirs] = TextOperation.transform(this.inFlight.operation, theirs);
            if (this.waiting !== null)
                [this.waiting, theirs] = TextOperation.transform(this.waiting, theirs);
            if (!theirs.isNoop())
                this.view.applyRemote(theirs);
        }

        // With nothing of its own pending, the page has exactly the server's text
        if (!this.hasPending() && this.view.getText() !== this.serverText) {
            void this.join(true);
            return;
        }
        this.updateState();
    }

    private close(text: string): void {
        if (!this.isActive)
            return;
        this.stop();
        this.setState('closed');
        this.events.onClosed(text);
    }

    private updateState(): void {
        if (!this.isActive)
            return;
        if (this.isJoining)
            this.setState('joining');
        else if (!this.hasPending())
            this.setState('saved');
        else
            this.setState(live.isConnected() ? 'saving' : 'offline');
    }

    private setState(state: LiveEditingState): void {
        if (state === this.state)
            return;
        this.state = state;
        this.events.onStateChange(state);
        if (state === 'saved' || state === 'closed') {
            const waiting = this.whenSaved;
            this.whenSaved = [];
            for (const resolve of waiting)
                resolve();
        }
    }
}
