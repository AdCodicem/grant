import {
  Alert,
  Anchor,
  Group,
  Loader,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router";

import { describeDuration } from "../access/durations";
import { RequestActions } from "../access/RequestActions";
import { RequestStateBadge } from "../access/RequestStateBadge";
import { accessKeys, listMyRequests, type AccessRequest } from "../api/access";
import { errorMessage } from "../api/client";
import { formatInstant, formatWindow } from "../format";
import { KindBadge } from "../inventory/KindBadge";
import { profileLabels } from "../inventory/labels";

/** The user's own requests and grants, newest first, with cancel and relinquish. */
export function MyAccessPage() {
  const requests = useQuery({
    queryKey: accessKeys.myRequests,
    queryFn: listMyRequests,
  });

  return (
    <Stack gap="md">
      <Title order={1}>My access</Title>
      <Text c="dimmed">
        Your requests and grants. Request access from a database's page; a grant
        ends on its own at the end of its window.
      </Text>
      {requests.isPending && <Loader aria-label="Loading your requests" />}
      {requests.isError && (
        <Alert color="red" title="Your requests could not be listed">
          {errorMessage(requests.error)}
        </Alert>
      )}
      {requests.isSuccess && requests.data.length === 0 && (
        <Text c="dimmed">
          No request yet.{" "}
          <Anchor component={Link} to="/databases">
            Find a database
          </Anchor>{" "}
          to request access to it.
        </Text>
      )}
      {requests.isSuccess && requests.data.length > 0 && (
        <Table striped highlightOnHover>
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Database</Table.Th>
              <Table.Th>Profile</Table.Th>
              <Table.Th>Duration</Table.Th>
              <Table.Th>State</Table.Th>
              <Table.Th>When</Table.Th>
              <Table.Th />
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {requests.data.map((request) => (
              <Table.Tr key={request.id}>
                <Table.Td>
                  <Group gap="xs">
                    <Anchor component={Link} to={`/requests/${request.id}`}>
                      {request.database.name}
                    </Anchor>
                    <KindBadge kind={request.database.environmentKind} />
                  </Group>
                </Table.Td>
                <Table.Td>{profileLabels[request.profile]}</Table.Td>
                <Table.Td>{describeDuration(request.duration)}</Table.Td>
                <Table.Td>
                  <RequestStateBadge request={request} />
                </Table.Td>
                <Table.Td>
                  <Text size="sm">{when(request)}</Text>
                </Table.Td>
                <Table.Td>
                  <RequestActions
                    request={request}
                    only={["cancel", "relinquish"]}
                    size="xs"
                  />
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      )}
    </Stack>
  );
}

function when(request: AccessRequest): string {
  if (request.grant !== null) {
    return formatWindow(request.grant.start, request.grant.end);
  }
  return `Submitted ${formatInstant(request.submittedAt)}`;
}
