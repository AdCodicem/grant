import {
  Alert,
  AppShell,
  Button,
  Center,
  Group,
  Loader,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { NavLink, Outlet, useLocation } from "react-router";

import { errorMessage } from "../api/client";
import { signInUrl, signOut } from "../api/session";
import { leaveTo } from "../browser";
import { useSession } from "../session/useSession";

/** The frame of every page: the header, and the sign-in screen when nobody is signed in. */
export function Layout() {
  const { user, isLoading, error, isInventoryAdministrator } = useSession();
  const location = useLocation();

  if (isLoading) {
    return (
      <Center h="100vh">
        <Loader aria-label="Loading" />
      </Center>
    );
  }

  if (user === null) {
    return (
      <Center h="100vh">
        <Stack align="center" gap="md" maw={420} p="md">
          <Title order={1}>Grant</Title>
          <Text ta="center">
            Production database governance. Sign in to see the databases you can
            request.
          </Text>
          {error !== null && (
            <Alert color="red" title="The session could not be read">
              {errorMessage(error)}
            </Alert>
          )}
          <Button
            component="a"
            href={signInUrl(location.pathname + location.search)}
          >
            Sign in
          </Button>
        </Stack>
      </Center>
    );
  }

  const handleSignOut = async () => {
    leaveTo(await signOut());
  };

  return (
    <AppShell header={{ height: 56 }} padding="md">
      <AppShell.Header>
        <Group h="100%" px="md" justify="space-between">
          <Group gap="lg">
            <Title order={3} component="span">
              Grant
            </Title>
            <nav aria-label="Main">
              <Group gap="md">
                <NavLink to="/databases">Databases</NavLink>
                <NavLink to="/environments">Environments</NavLink>
              </Group>
            </nav>
          </Group>
          <Group gap="sm">
            <Text size="sm">
              {user.name ?? user.subject}
              {isInventoryAdministrator ? " (inventory administrator)" : ""}
            </Text>
            <Button
              variant="subtle"
              size="xs"
              onClick={() => void handleSignOut()}
            >
              Sign out
            </Button>
          </Group>
        </Group>
      </AppShell.Header>
      <AppShell.Main>
        <Outlet />
      </AppShell.Main>
    </AppShell>
  );
}
