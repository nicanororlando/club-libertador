import { randomUUID } from 'node:crypto';

export type Cleanup = () => Promise<void>;

/**
 * Synthetic test data. Feature specs add one builder per resource that creates it through the API,
 * names it with `id()` and registers its deletion with `track()`.
 */
export interface DataFactory {
  /** A unique synthetic id, prefixed `auto-` so leftovers are easy to find and purge. */
  id(resource: string): string;
}

export class SyntheticDataFactory implements DataFactory {
  private readonly cleanups: Cleanup[] = [];

  id(resource: string): string {
    return `auto-${resource}-${randomUUID()}`;
  }

  protected track(cleanup: Cleanup): void {
    this.cleanups.push(cleanup);
  }

  async cleanup(): Promise<void> {
    const errors: unknown[] = [];
    for (const cleanup of this.cleanups.splice(0).reverse()) {
      try {
        await cleanup();
      } catch (error) {
        errors.push(error);
      }
    }
    if (errors.length > 0) {
      throw new AggregateError(errors, `dataFactory cleanup failed for ${errors.length} item(s)`);
    }
  }
}

/** The factory of read-only environments: any use throws, so no test can create data there. */
export function readonlyDataFactory(): DataFactory {
  return new Proxy({} as DataFactory, {
    get(_target, property) {
      // Let promise resolution and inspection probe the object without tripping the guard.
      if (property === 'then' || typeof property === 'symbol') {
        return undefined;
      }
      throw new Error(`write blocked in read-only environment: dataFactory.${property} creates data`);
    },
  });
}
