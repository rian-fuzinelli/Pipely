"use client";

import { useQueryClient } from "@tanstack/react-query";
import clsx from "clsx";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { api } from "@/lib/api";
import { can, useMe } from "@/lib/auth";
import type { Role } from "@/lib/types";

const nav: { href: string; label: string; role: Role }[] = [
  { href: "/flows", label: "Flows", role: "Viewer" },
  { href: "/executions", label: "Executions", role: "Viewer" },
  { href: "/schedules", label: "Schedules", role: "Viewer" },
  { href: "/credentials", label: "Credentials", role: "Viewer" },
  { href: "/users", label: "Users", role: "Admin" },
  { href: "/settings", label: "Settings", role: "Admin" },
];

/** Signed-in shell. Anonymous visitors go to /login; the API still enforces every role check. */
export default function AppLayout({ children }: { children: ReactNode }) {
  const { data: me, isLoading } = useMe();
  const router = useRouter();
  const pathname = usePathname();
  const queryClient = useQueryClient();

  useEffect(() => {
    if (!isLoading && !me) router.replace("/login");
  }, [isLoading, me, router]);

  if (!me) return null;

  const logout = async () => {
    await api.post("/auth/logout");
    queryClient.clear();
    router.replace("/login");
  };

  return (
    <div className="flex min-h-screen">
      <aside className="flex w-52 shrink-0 flex-col border-r border-zinc-800 bg-zinc-900/50 p-3">
        <Link href="/flows" className="mb-6 px-2 text-lg font-semibold text-violet-300">
          Pipely
        </Link>
        <nav className="flex flex-col gap-0.5">
          {nav
            .filter((n) => can(me, n.role))
            .map((n) => (
              <Link
                key={n.href}
                href={n.href}
                className={clsx(
                  "rounded-md px-2 py-1.5 text-sm",
                  pathname.startsWith(n.href) ? "bg-zinc-800 text-zinc-100" : "text-zinc-400 hover:text-zinc-100",
                )}
              >
                {n.label}
              </Link>
            ))}
        </nav>
        <div className="mt-auto space-y-1 px-2 text-xs text-zinc-500">
          <p className="truncate" title={me.email}>{me.email}</p>
          <p data-testid="role">{me.role}</p>
          <button onClick={logout} className="text-zinc-400 hover:text-zinc-100">
            Sign out
          </button>
        </div>
      </aside>
      <main className="min-w-0 flex-1 p-6">{children}</main>
    </div>
  );
}
