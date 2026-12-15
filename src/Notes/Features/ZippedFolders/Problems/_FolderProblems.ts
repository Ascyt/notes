// What is wrong with the archived folder of the page, and the buttons that solve it (_FolderProblems.cshtml): POST <folder>?problem=<way> with
// { found, password }, where `found` stands for what the page shows (the server does nothing if that changed meanwhile). What deletes
// something asks first. Once it is solved, the page is loaded again.
(function () {
    const root = document.getElementById('folder-problems')!;
    const address = root.dataset.address!;
    const texts = textsOf('problem-texts');
    const token = () => document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;

    // ---- Solving

    async function solve(button: HTMLButtonElement): Promise<void> {
        const { solution, question, then, passwordField } = button.dataset;
        if (question && !window.confirm(question))
            return;
        const password = passwordField ? document.getElementById(passwordField) as HTMLInputElement : null;
        const problem = button.closest<HTMLElement>('[data-problem]')!;

        const failure = await whileBusy(async function (cover): Promise<string | null> {
            const id = live.newId();
            cover.follow(id);
            try {
                const response = await fetch(`${address}?problem=${solution}`, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token(), 'Content-Type': 'application/json', ...live.operationHeaders(id) },
                    body: JSON.stringify({ found: problem.dataset.found, password: password?.value || null })
                });
                return response.ok ? null : (await response.text()) || fillIn(texts.failedWithStatus, { status: response.status });
            } catch {
                return texts.connectionLost;
            }
        }, { blockPage: true, message: button.textContent! });

        if (failure !== null) {
            notify(failure, 'danger');
            password?.focus();
            return;
        }
        if (then)
            window.location.href = then;
        else
            window.location.reload();
    }

    root.querySelectorAll<HTMLButtonElement>('[data-solution]').forEach(button => button.addEventListener('click', () => void solve(button)));
    root.querySelectorAll<HTMLButtonElement>('[data-zip-again]').forEach(button =>
        button.addEventListener('click', () => void window.archiveUnzipping.zipAndLeave('?zip=entry', button)));

    root.querySelectorAll<HTMLInputElement>('.folder-problem-password input').forEach(function (input) {
        const toggle = document.getElementById(input.id + '-toggle')!;
        toggle.addEventListener('click', function () {
            const shown = input.type === 'password';
            input.type = shown ? 'text' : 'password';
            toggle.setAttribute('aria-pressed', String(shown));
        });
        // Enter does what the password is for
        input.addEventListener('keydown', function (e) {
            if (e.key === 'Enter')
                root.querySelector<HTMLButtonElement>(`[data-password-field="${input.id}"]`)!.click();
        });
    });

    // ---- Which of the files next to the archive the folder has already, with the same contents (GET <folder>?problem=compare)

    async function compare(problem: HTMLElement): Promise<number> {
        const response = await fetch(`${address}?problem=compare`, { headers: { 'Accept': 'application/json' } });
        if (!response.ok)
            throw new Error(await response.text());
        const { same } = await response.json() as { same: string[] };
        problem.querySelectorAll<HTMLElement>('[data-entry]').forEach(entry =>
            entry.querySelector<HTMLElement>('[data-same-contents]')!.hidden = !same.includes(entry.dataset.entry!));
        return same.length;
    }

    // (By itself where that is quick; otherwise a button does it, as it reads all of them)
    root.querySelectorAll<HTMLElement>('[data-problem][data-compares="true"]').forEach(problem => void compare(problem).catch(() => { }));
    root.querySelectorAll<HTMLButtonElement>('[data-compare]').forEach(button => button.addEventListener('click', async function () {
        setButtonBusy(button, true);
        try {
            if (await compare(button.closest<HTMLElement>('[data-problem]')!) === 0)
                notify(texts.noneTheSame, 'info');
        } catch (e) {
            notify((e as Error).message || texts.connectionLost, 'danger');
        } finally {
            setButtonBusy(button, false);
        }
    }));
})();
