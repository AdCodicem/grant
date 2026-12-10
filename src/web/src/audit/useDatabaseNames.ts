import { useQuery } from "@tanstack/react-query";
import { useMemo } from "react";

import { listDatabases } from "../api/inventory";
import { useSession } from "../session/useSession";

/**
 * The names of the databases the user can see, by identifier: the governed ones, and the
 * retired ones for administrators, the only users the host lists them to. A record about
 * a database the user cannot see shows its identifier.
 */
export function useDatabaseNames(): ReadonlyMap<string, string> {
  const { isInventoryAdministrator } = useSession();
  const filters = { environment: null, kind: null };
  const active = useQuery({
    queryKey: ["databases", { status: "active", ...filters }],
    queryFn: () => listDatabases({ status: "active", ...filters }),
  });
  const retired = useQuery({
    queryKey: ["databases", { status: "retired", ...filters }],
    queryFn: () => listDatabases({ status: "retired", ...filters }),
    enabled: isInventoryAdministrator,
  });
  return useMemo(
    () =>
      new Map(
        [...(active.data ?? []), ...(retired.data ?? [])].map((database) => [
          database.id,
          database.name,
        ]),
      ),
    [active.data, retired.data],
  );
}
