import { describe, expect, it, vi } from "vitest";
import { createBus } from "./bus.js";

type Event = { type: "customer.changed"; id: string } | { type: "order.placed"; id: string };

describe("the example-data bus", () => {
  it("hands an event to the listeners of its type, in order", () => {
    const bus = createBus<Event>();
    const heard: string[] = [];
    bus.on("customer.changed", (e) => heard.push(`first ${e.id}`));
    bus.on("customer.changed", (e) => heard.push(`second ${e.id}`));
    bus.on("order.placed", () => heard.push("order"));
    bus.publish({ type: "customer.changed", id: "c-1" });
    expect(heard).toEqual(["first c-1", "second c-1"]);
  });

  it("stops one listener", () => {
    const bus = createBus<Event>();
    const listener = vi.fn();
    const stop = bus.on("order.placed", listener);
    bus.on("order.placed", listener);
    stop();
    bus.publish({ type: "order.placed", id: "o-1" });
    expect(listener).toHaveBeenCalledTimes(1);
  });

  it("is quiet when nobody listens, and keeps buses apart", () => {
    const one = createBus<Event>();
    const other = createBus<Event>();
    const listener = vi.fn();
    one.on("order.placed", listener);
    other.publish({ type: "order.placed", id: "o-1" });
    expect(listener).not.toHaveBeenCalled();
  });
});
