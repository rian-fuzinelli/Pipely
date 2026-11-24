import type { ReactNode } from "react";

export type Language = "json" | "shell" | "text";

type Kind = "key" | "string" | "number" | "literal" | "placeholder" | "command" | "comment" | "punct" | "flag";
type Token = { text: string; kind?: Kind };

const rules: Record<Language, [RegExp, Kind][]> = {
  json: [
    [/"(?:[^"\\]|\\.)*"(?=\s*:)/y, "key"],
    [/"(?:[^"\\]|\\.)*"/y, "string"],
    [/-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?/y, "number"],
    [/\b(?:true|false|null)\b/y, "literal"],
    [/[{}[\],:]/y, "punct"],
  ],
  shell: [
    [/#.*$/my, "comment"],
    [/'(?:[^'\\]|\\.)*'|"(?:[^"\\]|\\.)*"/y, "string"],
    [/\s-{1,2}[A-Za-z][\w-]*/y, "flag"],
    [/^(?:curl|docker|dotnet|npm|cp|git|cd|openssl)\b/my, "command"],
  ],
  text: [[/\{\{[\s\S]*?\}\}/y, "placeholder"]],
};

/**
 * A tiny highlighter for the short snippets on the home page. Strings match any content first; {{ }} placeholders
 * are split out of them afterwards, so quotes keep their color. The concatenated tokens always equal the input.
 */
export function tokenize(code: string, language: Language): Token[] {
  const tokens: Token[] = [];
  let plain = "";
  let index = 0;
  outer: while (index < code.length) {
    for (const [pattern, kind] of rules[language]) {
      pattern.lastIndex = index;
      const match = pattern.exec(code);
      if (match && match.index === index && match[0].length > 0) {
        if (plain) tokens.push({ text: plain });
        plain = "";
        if (kind === "string" && match[0].includes("{{")) {
          for (const part of match[0].split(/(\{\{[\s\S]*?\}\})/)) {
            if (part) tokens.push({ text: part, kind: part.startsWith("{{") ? "placeholder" : "string" });
          }
        } else {
          tokens.push({ text: match[0], kind });
        }
        index += match[0].length;
        continue outer;
      }
    }
    plain += code[index];
    index++;
  }
  if (plain) tokens.push({ text: plain });
  return tokens;
}

const color: Record<Kind, string> = {
  key: "text-ink",
  string: "text-moss",
  number: "text-brass",
  literal: "text-brass",
  placeholder: "rounded-sm bg-pipe-wash text-pipe-deep",
  command: "font-semibold text-pipe-deep",
  comment: "text-ink-faint",
  punct: "text-ink-faint",
  flag: "text-water",
};

export function Highlighted({ code, language }: { code: string; language: Language }): ReactNode {
  return tokenize(code, language).map((t, i) =>
    t.kind ? (
      <span key={i} className={color[t.kind]}>
        {t.text}
      </span>
    ) : (
      t.text
    ),
  );
}
