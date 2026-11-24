"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { Logo } from "@/components/Logo";
import { Button, ErrorText, Input, Label } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import type { CurrentUser } from "@/lib/types";

/** Login, or first-run setup of the Admin account while the instance has no users. */
export default function LoginPage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");

  const setup = useQuery({ queryKey: ["setup"], queryFn: () => api.get<{ required: boolean }>("/auth/setup") });
  const isSetup = setup.data?.required ?? false;

  const submit = useMutation({
    mutationFn: () => api.post<CurrentUser>(isSetup ? "/auth/setup" : "/auth/login", { email, password }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["me"] });
      router.replace("/flows");
    },
  });

  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    submit.mutate();
  };

  return (
    <main className="grid min-h-screen lg:grid-cols-[1fr_minmax(420px,520px)]">
      <section aria-hidden className="relative hidden overflow-hidden border-r border-line lg:block">
        <DraftingSheet />
      </section>

      <section className="flex items-center justify-center bg-paper px-6 py-12">
        <form onSubmit={onSubmit} className="w-full max-w-sm">
          <Logo className="mb-6 h-10 w-10" />
          <h1 className="font-[family-name:var(--font-condensed)] text-3xl font-semibold tracking-tight text-ink">
            {isSetup ? "Set up Pipely" : "Sign in to Pipely"}
          </h1>
          <p className="mt-2 text-sm text-ink-soft">
            {isSetup
              ? "Create the Admin account. You can invite editors and viewers afterwards."
              : "Build flows on a canvas, run them on a schedule and see every run's history."}
          </p>

          <div className="mt-8 space-y-4">
            <label className="block">
              <Label>Email</Label>
              <Input type="email" required autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />
            </label>
            <label className="block">
              <Label hint={isSetup ? "upper and lower case, a number and a symbol" : undefined}>Password</Label>
              <Input
                type="password"
                required
                autoComplete={isSetup ? "new-password" : "current-password"}
                value={password}
                onChange={(e) => setPassword(e.target.value)}
              />
            </label>
          </div>

          <div className="mt-6">
            <ErrorText>{submit.error && errorText(submit.error)}</ErrorText>
            <Button variant="primary" type="submit" className="h-10 w-full" disabled={submit.isPending}>
              {isSetup ? "Create Admin" : "Sign in"}
            </Button>
          </div>
        </form>
      </section>
    </main>
  );
}

/** A quiet schematic of a flow on drafting paper: trigger, action, notification. */
function DraftingSheet() {
  return (
    <svg className="absolute inset-0 h-full w-full" preserveAspectRatio="xMidYMid slice" viewBox="0 0 800 600">
      <defs>
        <pattern id="grid-minor" width="20" height="20" patternUnits="userSpaceOnUse">
          <path d="M20 0H0V20" fill="none" stroke="var(--color-line)" strokeWidth="0.6" />
        </pattern>
        <pattern id="grid-major" width="100" height="100" patternUnits="userSpaceOnUse">
          <rect width="100" height="100" fill="url(#grid-minor)" />
          <path d="M100 0H0V100" fill="none" stroke="var(--color-line-strong)" strokeWidth="0.8" />
        </pattern>
      </defs>
      <rect width="800" height="600" fill="var(--color-chalk)" />
      <rect width="800" height="600" fill="url(#grid-major)" />

      <g fill="none" strokeLinecap="round">
        <path d="M250 300H350" stroke="var(--color-pipe)" strokeWidth="6" />
        <path d="M470 300c40 0 40-80 80-80h20" stroke="var(--color-pipe)" strokeWidth="6" />
        <path d="M470 300c40 0 40 80 80 80h20" stroke="var(--color-line-strong)" strokeWidth="6" />
      </g>

      <Fitting x={130} y={270} title="Folder" kind="Trigger" accent="var(--color-brass)" lamp="var(--color-moss)" />
      <Fitting x={350} y={270} title="Rename file" kind="File" accent="var(--color-pipe)" lamp="var(--color-moss)" />
      <Fitting x={570} y={190} title="Notify team" kind="Discord" accent="var(--color-pipe)" lamp="var(--color-moss)" />
      <Fitting x={570} y={350} title="Write log" kind="CSV" accent="var(--color-pipe)" lamp="var(--color-line-strong)" />
    </svg>
  );
}

function Fitting({ x, y, title, kind, accent, lamp }: { x: number; y: number; title: string; kind: string; accent: string; lamp: string }) {
  return (
    <g transform={`translate(${x} ${y})`}>
      <rect width="120" height="60" rx="10" fill="var(--color-paper)" stroke="var(--color-ink)" strokeWidth="1.5" />
      <rect width="5" height="60" rx="2" fill={accent} />
      <circle cx="104" cy="16" r="4" fill={lamp} />
      <text x="16" y="27" fontSize="13" fontWeight="600" fill="var(--color-ink)" fontFamily="var(--font-sans)">{title}</text>
      <text x="16" y="45" fontSize="11" fill="var(--color-ink-faint)" fontFamily="var(--font-sans)">{kind}</text>
    </g>
  );
}
