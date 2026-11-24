import { describe, expect, it } from "vitest";
import { tokenize } from "./highlight";

describe("tokenize", () => {
  const samples: [string, Parameters<typeof tokenize>[1]][] = [
    ['[{ "name": "{{ $json.size / 1000 }} kB", "n": -1.5e3, "ok": true }]', "json"],
    ["docker compose --profile proxy up -d # start\ncurl -X POST 'http://x/hooks/{{id}}'", "shell"],
    ["Hello {{ $json.user }}, total {{ $json.qty * 2 }}", "text"],
  ];

  it.each(samples)("keeps the original text intact: %s", (code, language) => {
    expect(tokenize(code, language).map((t) => t.text).join("")).toBe(code);
  });

  it("colors strings that contain placeholders and splits the placeholder out", () => {
    const tokens = tokenize('{"v": "a {{ $json.x }} b"}', "json");
    expect(tokens.filter((t) => t.kind === "placeholder").map((t) => t.text)).toEqual(["{{ $json.x }}"]);
    expect(tokens.filter((t) => t.kind === "string").map((t) => t.text)).toEqual(['"a ', ' b"']);
  });
});
