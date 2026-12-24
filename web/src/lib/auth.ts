"use client";

import { useQuery } from "@tanstack/react-query";
import { api, ApiError } from "./api";
import { siteOnly } from "./site";
import type { CurrentUser, Role } from "./types";

export function useMe() {
  return useQuery({
    queryKey: ["me"],
    queryFn: async () => {
      try {
        return await api.get<CurrentUser>("/auth/me");
      } catch (e) {
        if (e instanceof ApiError && e.status === 401) return null;
        throw e;
      }
    },
    staleTime: 60_000,
    enabled: !siteOnly,
  });
}

const rank: Record<Role, number> = { Viewer: 0, Editor: 1, Admin: 2 };

export const can = (user: CurrentUser | null | undefined, role: Role) => !!user && rank[user.role] >= rank[role];

export function useCan(role: Role) {
  return can(useMe().data, role);
}
