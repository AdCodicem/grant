import { useQuery } from "@tanstack/react-query";

import {
  auditorRole,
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
  /**
   * Whether the user reads the whole audit trail and checks its integrity: auditors and
   * inventory administrators. The others read their own actions and those about the
   * databases they own; the host decides every record.
   */
  readsWholeAuditTrail: boolean;
}

export const sessionQueryKey = ["session"] as const;

export function useSession(): Session {
  const query = useQuery({
    queryKey: sessionQueryKey,
    queryFn: getSessionUser,
    staleTime: 60_000,
  });
  const user = query.data ?? null;
  const isInventoryAdministrator =
    user?.roles.includes(inventoryAdministratorRole) ?? false;
  return {
    user,
    isLoading: query.isPending,
    error: query.error,
    isInventoryAdministrator,
    readsWholeAuditTrail:
      isInventoryAdministrator || (user?.roles.includes(auditorRole) ?? false),
  };
}
