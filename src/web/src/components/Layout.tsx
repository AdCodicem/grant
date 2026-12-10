import {
  Alert,
  AppShell,
  Badge,
  Button,
  Center,
  Group,
  Loader,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { NavLink, Outlet, useLocation } from "react-router";

import { accessKeys, listApprovals } from "../api/access";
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
            <MainNav isInventoryAdministrator={isInventoryAdministrator} />
          </Group>
          <Group gap="sm">
            <Text size="sm">
              {user.name ?? user.subject}
              {isInventoryAdministrator ? " (inventory administrator)" : ""}
            </Text>
            <Button
              variant="subtle"
              size="xs"
              component={NavLink}
              to="/activity"
            >
              My activity
            </Button>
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

/** How often the navigation counts the requests waiting for the user's decision. */
const approvalsRefreshInterval = 60_000;

function MainNav({
  isInventoryAdministrator,
}: {
  isInventoryAdministrator: boolean;
}) {
  const approvals = useQuery({
    queryKey: accessKeys.approvals,
    queryFn: listApprovals,
    refetchInterval: approvalsRefreshInterval,
  });
  const waiting = approvals.data?.length ?? 0;

  return (
    <nav aria-label="Main">
      <Group gap="md">
        <NavLink to="/databases">Databases</NavLink>
        <NavLink to="/environments">Environments</NavLink>
        <NavLink to="/access">My access</NavLink>
        <NavLink
          to="/approvals"
          style={{ display: "inline-flex", alignItems: "center" }}
        >
          Approvals
          {waiting > 0 && (
            <Badge
              ml={6}
              size="sm"
              circle
              color="red"
              aria-label={`${String(waiting)} waiting`}
            >
              {waiting}
            </Badge>
          )}
        </NavLink>
        {isInventoryAdministrator && <NavLink to="/policies">Policies</NavLink>}
        <NavLink to="/audit">Audit trail</NavLink>
      </Group>
    </nav>
  );
}
