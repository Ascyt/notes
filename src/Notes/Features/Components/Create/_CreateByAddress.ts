// Creates what the address of a directory asks for, and goes there (_CreateByAddress.cshtml): `?new-directory` a directory, `?new-file` a file.
// The rest of the address goes along, so they can be chained:
//
//   /docs?new-directory&new-file&edit   →  /docs/2026-12-13_20-15?new-file&edit   →  /docs/2026-12-13_20-15/2026-12-13_20-15.md?edit
(function () {
    const element = document.getElementById('create-by-address')!;
    const texts = textsOf('create-texts');
    // What each parameter creates, as ?create= takes it
    const kinds = new Map([[element.dataset.newDirectory!, 'directory'], [element.dataset.newFile!, 'file']]);

    // Kept as they are written, as they are passed on ("edit" would become "edit=" through URLSearchParams)
    const parameters = location.search.slice(1).split('&').filter(parameter => parameter !== '');
    const kindOf = (parameter: string) => kinds.get(parameter.split('=')[0].toLowerCase());
    const toQuery = (some: string[]) => some.length === 0 ? '' : '?' + some.join('&');

    async function createFirst(): Promise<void> {
        const index = parameters.findIndex(parameter => kindOf(parameter) !== undefined);
        if (index < 0)
            return;
        // A page the browser loads ahead, in case it is opened, creates nothing until it is
        if (document.prerendering)
            await new Promise(resolve => document.addEventListener('prerenderingchange', resolve, { once: true }));

        // Taken out of the address before anything is created, so that loading the page again doesn't create another
        history.replaceState(history.state, '', location.pathname + toQuery(parameters.filter(parameter => kindOf(parameter) === undefined))
            + location.hash);

        const token = element.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        const { createdAt, problem } = await whileBusy(async function (): Promise<{ createdAt?: URL; problem?: string }> {
            try {
                const response = await fetch(location.pathname + '?create=' + kindOf(parameters[index]), {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token }
                });
                // It answers with a redirect to what it created, which counts whatever is answered there (it may not be readable)
                return response.redirected
                    ? { createdAt: new URL(response.url) }
                    : { problem: await response.text() || fillIn(texts.createFailed, { status: response.status }) };
            } catch {
                return { problem: fillIn(texts.createFailed, { status: 'network error' }) };
            }
        }, { blockPage: true, message: texts.creating });

        if (createdAt === undefined) {
            notify(problem!, 'danger');
            return;
        }
        // In place of this page, so that going back doesn't lead to it
        location.replace(createdAt.pathname + toQuery(parameters.filter((_, i) => i !== index)) + createdAt.hash);
    }

    // Once the page is there: the messages and what covers the page are further down
    document.addEventListener('DOMContentLoaded', () => void createFirst());
})();
