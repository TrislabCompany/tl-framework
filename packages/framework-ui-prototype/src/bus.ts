// The events between the modules of the example data, in memory and at once. It stands for the Outbox and the broker
// of the backend: a module publishes what happened, with ids and the changed fields; every module that keeps a
// snapshot of it follows. The product names its own events.

export interface Bus<E extends { type: string }> {
  /** Listens to one type of event. Returns the function that stops listening. */
  on<T extends E["type"]>(type: T, handler: (event: Extract<E, { type: T }>) => void): () => void;
  /** Hands the event to every listener of its type, in the order they started listening. */
  publish(event: E): void;
}

export function createBus<E extends { type: string }>(): Bus<E> {
  const handlers = new Map<string, ((event: E) => void)[]>();
  return {
    on<T extends E["type"]>(type: T, handler: (event: Extract<E, { type: T }>) => void) {
      // Each `on` is a listener of its own, so the same function added twice is heard twice and stopped one at a time.
      const listener = (event: E) => handler(event as Extract<E, { type: T }>);
      handlers.set(type, [...(handlers.get(type) ?? []), listener]);
      return () => {
        handlers.set(type, (handlers.get(type) ?? []).filter((h) => h !== listener));
      };
    },
    publish(event) {
      for (const handler of handlers.get(event.type) ?? []) handler(event);
    },
  };
}
