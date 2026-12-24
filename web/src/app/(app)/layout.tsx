"use client";

import { useQueryClient } from "@tanstack/react-query";
import clsx from "clsx";
import { CalendarClock, History, KeyRound, LogOut, Settings, Users, Workflow, type LucideIcon } from "lucide-react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { Logo } from "@/components/Logo";
import { api } from "@/lib/api";
import { can, useMe } from "@/lib/auth";
import type { Role } from "@/lib/types";

const nav: { href: string; label: string; role: Role; icon: LucideIcon }[] = [
  { href: "/flows", label: "Flows", role: "Viewer", icon: Workflow },
  { href: "/executions", label: "Executions", role: "Viewer", icon: History },
  { href: "/schedules", label: "Schedules", role: "Viewer", icon: CalendarClock },
  { href: "/credentials", label: "Credentials", role: "Viewer", icon: KeyRound },
  { href: "/users", label: "Users", role: "Admin", icon: Users },
  { href: "/settings", label: "Settings", role: "Admin", icon: Settings },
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

  // The flow editor is a full-bleed workspace; every other page sits on a padded column.
  const isEditor = /^\/flows\/[^/]+$/.test(pathname);
  const links = nav.filter((n) => can(me, n.role));

  return (
    <div className="flex min-h-screen flex-col md:flex-row">
      <aside className="flex shrink-0 flex-col border-b border-line bg-paper md:sticky md:top-0 md:h-screen md:w-52 md:border-b-0 md:border-r">
        <div className="flex items-center gap-2 px-4 py-3 md:py-5">
          <Link href="/flows" className="flex items-center gap-2 rounded-md font-[family-name:var(--font-condensed)] text-lg font-semibold text-ink">
            <Logo className="h-7 w-7" />
            Pipely
          </Link>
          <button onClick={logout} className="ml-auto rounded-md p-1.5 text-ink-soft hover:bg-chalk hover:text-ink md:hidden" aria-label="Sign out">
            <LogOut className="h-4 w-4" />
          </button>
        </div>
        <nav className="flex gap-1 overflow-x-auto px-2 pb-2 md:flex-col md:gap-0.5 md:overflow-visible md:pb-0">
          {links.map((n) => {
            const active = pathname.startsWith(n.href);
            return (
              <Link
                key={n.href}
                href={n.href}
                aria-current={active ? "page" : undefined}
                className={clsx(
                  "relative flex shrink-0 items-center gap-2.5 rounded-md px-3 py-2 text-sm transition-colors",
                  active ? "bg-pipe-wash font-medium text-pipe-deep" : "text-ink-soft hover:bg-chalk hover:text-ink",
                )}
              >
                {active && <span aria-hidden className="absolute inset-y-1.5 left-0 hidden w-[3px] rounded-full bg-pipe md:block" />}
                <n.icon className="h-4 w-4" aria-hidden />
                {n.label}
              </Link>
            );
          })}
        </nav>
        <div className="mt-auto hidden border-t border-line px-4 py-4 md:block">
          <p className="truncate text-sm text-ink" title={me.email}>{me.email}</p>
          <p className="text-[13px] text-ink-faint" data-testid="role">{me.role}</p>
          <button onClick={logout} className="mt-3 inline-flex items-center gap-1.5 text-[13px] text-ink-soft hover:text-ink">
            <LogOut className="h-3.5 w-3.5" aria-hidden />
            Sign out
          </button>
        </div>
      </aside>
      {/* Each page enters with a short rise (keyed by path), so navigating reads as arriving somewhere new. */}
      <main key={pathname} className={clsx("min-w-0 flex-1 animate-page", !isEditor && "mx-auto w-full max-w-6xl px-4 py-6 md:px-8 md:py-8")}>
        {children}
      </main>
    </div>
  );
}
