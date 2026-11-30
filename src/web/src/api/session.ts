import { api, ApiError } from "./client";

/** The signed-in user, as the host's session endpoint describes them. */
export interface SessionUser {
  subject: string;
  name: string | null;
  roles: string[];
  groups: string[];
}

/** The role that lets a user change the inventory. */
export const inventoryAdministratorRole = "grant-inventory-admin";

/** The signed-in user, or null when nobody is signed in. */
export async function getSessionUser(): Promise<SessionUser | null> {
  try {
    return await api.get<SessionUser>("/bff/user");
  } catch (error) {
    if (
      error instanceof ApiError &&
      (error.status === 401 || error.status === 404)
    ) {
      return null;
    }
    throw error;
  }
}

/** Where the browser goes to sign in, coming back to the current page. */
export function signInUrl(returnPath: string): string {
  return `/bff/login?${new URLSearchParams({ returnUrl: returnPath }).toString()}`;
}

export const signOut = () => api.post<undefined>("/bff/logout");
