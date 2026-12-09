// The live connection of the page (LiveHub, docs/development/live-connection.md): the server tells the page what happens as it happens, so
// that no script has to ask again and again. A script listens to a message by its name:
//
//   live.on('operations', list => …);
//
// Right after the page connected (also again, after its connection was lost) the server sends what is current, so a handler needs no
// first request of its own. Only the pages of logged-in users connect (the head has the address then, _Head.cshtml); elsewhere live.on
// does nothing.
//
// The page connects once it is loaded and stays connected while it is open. A lost connection is made again, waiting longer each time (up to half a
// minute, a little more or less so that not every page of a restarted server comes back at once), and it never gives up: the server also
// closes it on purpose now and then, to check the session again (LiveHub).
//
// The page names itself with a random id (live.pageId), the same for all its connections: a request for work that is kept while the page is
// open (an archive being made) sends it along in the header X-Notes-Page (live.pageHeaders()). It also says which entry it has open (its
// path, none on the app's own pages), for what the server tells the pages of an entry (work that begins or ends there), and when it was
// loaded, for the list of open tabs. live.stop() ends the connection for good (the tab was closed from another one).
//
// A script also asks the server (a method of LiveHub) with live.invoke(name, …), while live.isConnected(); live.onConnected(handler) runs the
// handler each time the page is connected (again), as what it asked for before may have to be asked again then (the file edited live).
(function () {
    const LONGEST_WAIT_MS = 30000;
    const PAGE_HEADER = 'X-Notes-Page';
    const handlers: Array<[string, (data: unknown) => void]> = [];
    const connectedHandlers: Array<() => void> = [];
    const disconnectedHandlers: Array<() => void> = [];
    let connection: SignalRConnection | null = null;
    let isConnected = false;
    let stopped = false; // for good: nothing connects again
    const openedAt = Date.now(); // when the page was loaded, for the list of open tabs

    function waitBefore(attempt: number): number {
        const wait = Math.min(LONGEST_WAIT_MS, 1000 * 2 ** attempt);
        return wait * (0.75 + Math.random() * 0.5);
    }

    // (randomUUID only exists on https and localhost: a site reached over plain http gets one made of random bytes)
    function newPageId(): string {
        if (typeof crypto.randomUUID === 'function')
            return crypto.randomUUID();
        const bytes = crypto.getRandomValues(new Uint8Array(16));
        const hex = [...bytes].map(b => b.toString(16).padStart(2, '0')).join('');
        return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
    }

    const pageId = newPageId();

    // (What a handler returns is dropped: SignalR would take it for the answer to a call of the server's, and fail)
    const listen = (on: SignalRConnection, message: string, handler: (data: unknown) => void) => on.on(message, data => { handler(data); });

    window.live = {
        pageId,
        pageHeaders: () => ({ [PAGE_HEADER]: pageId }),
        on(message, handler) {
            handlers.push([message, handler]);
            if (connection)
                listen(connection, message, handler);
        },
        onConnected(handler) {
            connectedHandlers.push(handler);
            if (isConnected)
                handler();
        },
        onDisconnected(handler) {
            disconnectedHandlers.push(handler);
        },
        isConnected: () => isConnected,
        async invoke(method, ...args) {
            if (!connection || !isConnected)
                throw new Error('Not connected.');
            return await connection.invoke(method, ...args);
        },
        available: false,
        stop() {
            stopped = true;
            disconnected();
            void connection?.stop();
        }
    };

    function disconnected(): void {
        if (!isConnected)
            return;
        isConnected = false;
        for (const handler of disconnectedHandlers) {
            try {
                handler();
            } catch (e) {
                console.error(e);
            }
        }
    }

    function connected(): void {
        isConnected = true;
        for (const handler of connectedHandlers) {
            try {
                handler();
            } catch (e) {
                console.error(e);
            }
        }
    }

    // Until it is connected: a start that fails is tried again (once connected, SignalR makes a lost connection again itself)
    async function connect(attempt: number): Promise<void> {
        if (stopped)
            return;
        try {
            await connection!.start();
            connected();
        } catch {
            setTimeout(() => void connect(attempt + 1), waitBefore(attempt));
        }
    }

    // The entry the page has open, as its address names it (without the slashes at either end, "" for the root); null on the app's pages
    function entryOfPage(): string | null {
        if (window.isAppAddress(window.location.pathname))
            return null;
        return decodeURIComponent(window.location.pathname).replace(/^\/+|\/+$/g, '');
    }

    const address = document.querySelector<HTMLMetaElement>('meta[name="live-address"]')?.content;
    if (!address || typeof signalR === 'undefined')
        return;
    const client = signalR;
    window.live.available = true;

    // Once the scripts of the page are there, so that what the server sends first finds their handlers (and isAppAddress is there)
    function start(): void {
        const entry = entryOfPage();
        connection = new client.HubConnectionBuilder()
            // (A WebSocket where it can be had; otherwise SignalR falls back to server-sent events, then long polling)
            .withUrl(address + '?page=' + pageId + '&opened=' + openedAt + (entry === null ? '' : '&path=' + encodeURIComponent(entry)))
            .withAutomaticReconnect({ nextRetryDelayInMilliseconds: context => waitBefore(context.previousRetryCount) })
            .configureLogging(client.LogLevel.Warning)
            .build();
        for (const [message, handler] of handlers)
            listen(connection, message, handler);
        connection.onreconnecting(disconnected);
        connection.onreconnected(connected);
        // Closed for good (what SignalR does once it can't connect again, or the server ends it): it starts over
        connection.onclose(() => {
            disconnected();
            if (!stopped)
                setTimeout(() => void connect(0), waitBefore(0));
        });
        void connect(0);
    }

    if (document.readyState === 'loading')
        document.addEventListener('DOMContentLoaded', start);
    else
        start();
})();
