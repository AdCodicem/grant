import { useQuery } from "@tanstack/react-query";

import {
  getSessionUser,
  inventoryAdministratorRole,
  type SessionUser,
} from "../api/session";

export interface Session {
  user: SessionUser | null;
  isLoading: boolean;
  error: unknown;
  /** Whether the user may change the inventory; the host enforces it on every call. */
  isInventoryAdministrator: boolean;
}

export const sessionQueryKey = ["session"] as const;

export function useSession(): Session {
  const query = useQuery({
    queryKey: sessionQueryKey,
    queryFn: getSessionUser,
    staleTime: 60_000,
  });
  const user = query.data ?? null;
  return {
    user,
    isLoading: query.isPending,
    error: query.error,
    isInventoryAdministrator:
      user?.roles.includes(inventoryAdministratorRole) ?? false,
  };
}
