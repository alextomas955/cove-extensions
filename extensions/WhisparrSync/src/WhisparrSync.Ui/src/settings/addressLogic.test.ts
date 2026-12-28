import { describe, expect, it, test } from "vitest";

import { STORED_SETTINGS } from "../common/lib/testAnswers";
import { addressOnPageHost, isAddressEdit, webAddressRefusal, whisparrBase } from "./addressLogic";

describe("deciding whether a result still describes the field", () => {
  it("reports no edit for a change that does not move the address", () => {
    expect(isAddressEdit("http://whisparr:6969", "http://whisparr:6969/")).toBe(false);
    expect(isAddressEdit("http://whisparr:6969", "  http://whisparr:6969 ")).toBe(false);
  });

  it("reports no edit for a change of letter case in the scheme or host", () => {
    expect(isAddressEdit("http://whisparr:6969", "HTTP://WHISPARR:6969")).toBe(false);
    expect(isAddressEdit("HTTP://HOST:6969", "http://host:6969/")).toBe(false);
  });

  // A reverse proxy can serve Whisparr under a path that is case-sensitive.
  it("reports an edit for a change of letter case in the path", () => {
    expect(isAddressEdit("http://nas/Whisparr", "http://nas/whisparr")).toBe(true);
    expect(isAddressEdit("http://nas/whisparr", "HTTP://NAS/whisparr/")).toBe(false);
  });

  it("reports an edit for a change that does", () => {
    expect(isAddressEdit("http://whisparr:6969", "http://whisparr:6970")).toBe(true);
    expect(isAddressEdit("http://whisparr:6969", "https://whisparr:6969")).toBe(true);
    expect(isAddressEdit("http://whisparr:6969", "")).toBe(true);
  });
});

test.each([
  { webAddress: "", base: "http://whisparr:6969" },
  { webAddress: "whisparr.lan", base: "http://whisparr:6969" },
  { webAddress: " https://whisparr.example ", base: "https://whisparr.example" },
])("links open Whisparr at $base for the web address '$webAddress'", ({ webAddress, base }) =>
  expect(whisparrBase({ ...STORED_SETTINGS, webAddress })).toBe(base),
);

test.each([
  { address: "http://whisparr:6969", shown: "http://192.168.1.10:6969" },
  { address: " HTTP://Whisparr:6969/base ", shown: "HTTP://192.168.1.10:6969/base" },
  { address: "http://whisparr", shown: "http://192.168.1.10" },
  { address: "http://localhost:6969", shown: null },
  { address: "http://192.168.1.10:6969", shown: null },
  { address: "http://[::1]:6969", shown: null },
  { address: "https://whisparr.example", shown: null },
  { address: "whisparr", shown: null },
  { address: "", shown: null },
])("a page at 192.168.1.10 replaces '$address' by $shown", ({ address, shown }) =>
  expect(addressOnPageHost(address, "192.168.1.10")).toBe(shown),
);

test("a browser that opened Cove by a bare name can open Whisparr by the same one", () => {
  expect(addressOnPageHost("http://NAS:6969", "nas")).toBeNull();
  expect(addressOnPageHost("http://whisparr:6969", "nas")).toBe("http://nas:6969");
});

test.each([
  { webAddress: "", refused: false },
  { webAddress: "whisparr.lan:6969", refused: true },
  { webAddress: "http://whisparr.lan", refused: false },
])("the web address '$webAddress' is refused: $refused", ({ webAddress, refused }) =>
  expect(webAddressRefusal(webAddress) !== null).toBe(refused),
);
