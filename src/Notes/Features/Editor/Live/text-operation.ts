// A change of a text, as a walk through all of it, the same as the server's (TextOperation.cs): a positive number keeps that many characters,
// a negative one deletes that many, a string is inserted (as ot.js writes them). Two changes made at the same time on the same text are brought
// after each other with transform(), which is how the edits of several pages are merged (live-editing.ts).
type TextStep = number | string;

class TextOperation {
    steps: TextStep[] = [];
    baseLength = 0;   // of the text it is applied to (UTF-16 units)
    targetLength = 0; // of the text it makes

    static fromSteps(steps: TextStep[]): TextOperation {
        const operation = new TextOperation();
        for (const step of steps) {
            if (typeof step === 'string')
                operation.insert(step);
            else if (step > 0)
                operation.retain(step);
            else
                operation.delete(-step);
        }
        return operation;
    }

    isNoop(): boolean {
        return this.steps.every(step => typeof step === 'number' && step > 0);
    }

    retain(count: number): this {
        if (count <= 0)
            return this;
        this.baseLength += count;
        this.targetLength += count;
        const last = this.steps.length - 1;
        if (last >= 0 && TextOperation.isRetain(this.steps[last]))
            this.steps[last] = (this.steps[last] as number) + count;
        else
            this.steps.push(count);
        return this;
    }

    insert(text: string): this {
        if (text === '')
            return this;
        this.targetLength += text.length;
        const steps = this.steps;
        const last = steps.length - 1;
        // Inserts come before deletes at the same place, as on the server
        if (last >= 0 && typeof steps[last] === 'string')
            steps[last] = (steps[last] as string) + text;
        else if (last >= 0 && TextOperation.isDelete(steps[last])) {
            if (last >= 1 && typeof steps[last - 1] === 'string')
                steps[last - 1] = (steps[last - 1] as string) + text;
            else
                steps.splice(last, 0, text);
        } else
            steps.push(text);
        return this;
    }

    delete(count: number): this {
        if (count <= 0)
            return this;
        this.baseLength += count;
        const last = this.steps.length - 1;
        if (last >= 0 && TextOperation.isDelete(this.steps[last]))
            this.steps[last] = (this.steps[last] as number) - count;
        else
            this.steps.push(-count);
        return this;
    }

    apply(text: string): string {
        if (text.length !== this.baseLength)
            throw new Error('The operation does not fit the length of the text.');
        const parts: string[] = [];
        let at = 0;
        for (const step of this.steps) {
            if (typeof step === 'string')
                parts.push(step);
            else if (step > 0) {
                parts.push(text.slice(at, at + step));
                at += step;
            } else
                at -= step;
        }
        return parts.join('');
    }

    // Where a place in the text it is applied to ends up (for the cursor of the simple view)
    transformIndex(index: number): number {
        let at = 0;
        let moved = index;
        for (const step of this.steps) {
            if (at > index)
                break;
            if (typeof step === 'string')
                moved += step.length;
            else if (step > 0)
                at += step;
            else {
                moved -= Math.min(-step, index - at);
                at -= step;
            }
        }
        return moved;
    }

    // This change followed by the next one, as one change
    compose(next: TextOperation): TextOperation {
        if (this.targetLength !== next.baseLength)
            throw new Error('The second operation must apply to what the first one makes.');
        const result = new TextOperation();
        const a = new StepReader(this.steps);
        const b = new StepReader(next.steps);
        while (!a.done() || !b.done()) {
            const stepA = a.current();
            const stepB = b.current();
            if (stepA !== null && TextOperation.isDelete(stepA)) {
                result.delete(-(stepA as number));
                a.next();
                continue;
            }
            if (stepB !== null && typeof stepB === 'string') {
                result.insert(stepB);
                b.next();
                continue;
            }
            if (stepA === null || stepB === null)
                throw new Error('The operations do not fit each other.');
            if (typeof stepA === 'string') {
                const length = Math.min(stepA.length, Math.abs(stepB as number));
                if (TextOperation.isRetain(stepB))
                    result.insert(stepA.slice(0, length));
                // (Inserted, then deleted: nothing)
                a.takeText(length);
                b.take(length);
            } else {
                const length = Math.min(stepA, Math.abs(stepB as number));
                if (TextOperation.isRetain(stepB))
                    result.retain(length);
                else
                    result.delete(length);
                a.take(length);
                b.take(length);
            }
        }
        return result;
    }

    // Two changes of the same text, made at the same time: each changed so that it applies after the other, with the same result. Where both
    // insert at the same place, the first one's text comes first (the server takes the page's change as the first, as it is here).
    static transform(first: TextOperation, second: TextOperation): [TextOperation, TextOperation] {
        if (first.baseLength !== second.baseLength)
            throw new Error('Both operations must be of the same text.');
        const firstPrime = new TextOperation();
        const secondPrime = new TextOperation();
        const a = new StepReader(first.steps);
        const b = new StepReader(second.steps);
        while (!a.done() || !b.done()) {
            const stepA = a.current();
            const stepB = b.current();
            if (typeof stepA === 'string') {
                firstPrime.insert(stepA);
                secondPrime.retain(stepA.length);
                a.next();
                continue;
            }
            if (typeof stepB === 'string') {
                firstPrime.retain(stepB.length);
                secondPrime.insert(stepB);
                b.next();
                continue;
            }
            if (stepA === null || stepB === null)
                throw new Error('The operations are not of the same text.');
            const count = Math.min(Math.abs(stepA), Math.abs(stepB));
            if (stepA > 0 && stepB > 0) {
                firstPrime.retain(count);
                secondPrime.retain(count);
            } else if (stepA < 0 && stepB > 0)
                firstPrime.delete(count);
            else if (stepA > 0 && stepB < 0)
                secondPrime.delete(count);
            a.take(count);
            b.take(count);
        }
        return [firstPrime, secondPrime];
    }

    // The change from one text to another: what lies between what both start and end with is replaced
    static between(from: string, to: string): TextOperation {
        const most = Math.min(from.length, to.length);
        let start = 0;
        while (start < most && from.charCodeAt(start) === to.charCodeAt(start))
            start++;
        let end = 0;
        while (end < most - start && from.charCodeAt(from.length - 1 - end) === to.charCodeAt(to.length - 1 - end))
            end++;
        // (Not between the two halves of a character)
        if (start > 0 && TextOperation.isHighSurrogate(from.charCodeAt(start - 1)))
            start--;
        if (end > 0 && TextOperation.isLowSurrogate(from.charCodeAt(from.length - end)))
            end--;
        return new TextOperation()
            .retain(start)
            .delete(from.length - start - end)
            .insert(to.slice(start, to.length - end))
            .retain(end);
    }

    // The change of a code editor's event: each change is a range of the text before it (Monaco's contentChanges)
    static fromEditorChanges(oldLength: number, changes: Array<{ rangeOffset: number; rangeLength: number; text: string }>): TextOperation {
        const operation = new TextOperation();
        let at = 0;
        for (const change of [...changes].sort((x, y) => x.rangeOffset - y.rangeOffset)) {
            operation.retain(change.rangeOffset - at);
            operation.delete(change.rangeLength);
            operation.insert(change.text);
            at = change.rangeOffset + change.rangeLength;
        }
        return operation.retain(oldLength - at);
    }

    // The check that the page's text is the server's (TextHash.cs): FNV-1a over the UTF-16 units
    static hash(text: string): number {
        let hash = 2166136261;
        for (let i = 0; i < text.length; i++) {
            hash ^= text.charCodeAt(i);
            hash = Math.imul(hash, 16777619) >>> 0;
        }
        return hash >>> 0;
    }

    private static isRetain(step: TextStep): boolean {
        return typeof step === 'number' && step > 0;
    }

    private static isDelete(step: TextStep): boolean {
        return typeof step === 'number' && step < 0;
    }

    private static isHighSurrogate(code: number): boolean {
        return code >= 0xD800 && code <= 0xDBFF;
    }

    private static isLowSurrogate(code: number): boolean {
        return code >= 0xDC00 && code <= 0xDFFF;
    }
}

// Goes through the steps, a part of a step at a time
class StepReader {
    private index = 0;
    private taken = 0;

    constructor(private readonly steps: TextStep[]) {
    }

    done(): boolean {
        return this.index >= this.steps.length;
    }

    // What is left of the current step (null: none left)
    current(): TextStep | null {
        if (this.done())
            return null;
        const step = this.steps[this.index];
        if (typeof step === 'string')
            return step.slice(this.taken);
        return step > 0 ? step - this.taken : step + this.taken;
    }

    next(): void {
        this.index++;
        this.taken = 0;
    }

    take(count: number): void {
        this.taken += count;
        if (this.taken === Math.abs(this.steps[this.index] as number))
            this.next();
    }

    takeText(count: number): void {
        this.taken += count;
        if (this.taken === (this.steps[this.index] as string).length)
            this.next();
    }
}
