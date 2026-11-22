"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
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
    <main className="flex min-h-screen items-center justify-center p-4">
      <form onSubmit={onSubmit} className="w-full max-w-sm space-y-4 rounded-xl border border-zinc-800 bg-zinc-900/60 p-6">
        <div>
          <h1 className="text-2xl font-semibold text-zinc-100">Pipely</h1>
          <p className="text-sm text-zinc-400">{isSetup ? "Create the first Admin account." : "Sign in to continue."}</p>
        </div>
        <label className="block">
          <Label>Email</Label>
          <Input type="email" required autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />
        </label>
        <label className="block">
          <Label>Password</Label>
          <Input
            type="password"
            required
            autoComplete={isSetup ? "new-password" : "current-password"}
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        </label>
        <ErrorText>{submit.error && errorText(submit.error)}</ErrorText>
        <Button variant="primary" type="submit" className="w-full justify-center" disabled={submit.isPending}>
          {isSetup ? "Create Admin" : "Sign in"}
        </Button>
      </form>
    </main>
  );
}
