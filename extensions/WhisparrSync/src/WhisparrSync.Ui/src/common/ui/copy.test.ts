import { describe, expect, it } from "vitest";

import * as copy from "./copy";

describe("a count reads the same wherever it is rendered", () => {
  // Hand-transcribed. An expectation computed from the module would always agree with it.
  it("groups every three digits and leaves shorter numbers alone", () => {
    expect(copy.groupThousands(0)).toBe("0");
    expect(copy.groupThousands(1)).toBe("1");
    expect(copy.groupThousands(999)).toBe("999");
    expect(copy.groupThousands(1000)).toBe("1,000");
    expect(copy.groupThousands(1648)).toBe("1,648");
  });

  it("groups a library-scale figure", () => {
    expect(copy.groupThousands(5898)).toBe("5,898");
    expect(copy.groupThousands(1234567)).toBe("1,234,567");
  });
});
