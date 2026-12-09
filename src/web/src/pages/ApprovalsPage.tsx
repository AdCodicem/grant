import {
  Alert,
  Button,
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
import { accessKeys, listApprovals } from "../api/access";
import { errorMessage } from "../api/client";
import { formatInstant } from "../format";
import { KindBadge } from "../inventory/KindBadge";
import { profileLabels } from "../inventory/labels";
import { PersonName } from "../people/PersonName";
import { usePeople } from "../people/usePeople";

/** The pending requests the user may decide, oldest first. */
export function ApprovalsPage() {
  const approvals = useQuery({
    queryKey: accessKeys.approvals,
    queryFn: listApprovals,
  });
  const people = usePeople(
    (approvals.data ?? []).map((request) => request.requester),
  );

  return (
    <Stack gap="md">
      <Title order={1}>Approvals</Title>
      <Text c="dimmed">
        The requests for the databases you own that wait for your decision,
        oldest first. Never your own: someone else decides those.
      </Text>
      {approvals.isPending && <Loader aria-label="Loading the approvals" />}
      {approvals.isError && (
        <Alert color="red" title="The approvals could not be listed">
          {errorMessage(approvals.error)}
        </Alert>
      )}
      {approvals.isSuccess && approvals.data.length === 0 && (
        <Text c="dimmed">No request waits for your decision.</Text>
      )}
      {approvals.isSuccess && approvals.data.length > 0 && (
        <Table striped highlightOnHover>
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Database</Table.Th>
              <Table.Th>Requester</Table.Th>
              <Table.Th>Profile</Table.Th>
              <Table.Th>Duration</Table.Th>
              <Table.Th>Reason</Table.Th>
              <Table.Th>Submitted</Table.Th>
              <Table.Th>Approvals</Table.Th>
              <Table.Th />
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {approvals.data.map((request) => (
              <Table.Tr key={request.id}>
                <Table.Td>
                  <Group gap="xs">
                    <span>{request.database.name}</span>
                    <KindBadge kind={request.database.environmentKind} />
                  </Group>
                </Table.Td>
                <Table.Td>
                  <PersonName
                    subject={request.requester}
                    person={people.get(request.requester)}
                  />
                </Table.Td>
                <Table.Td>{profileLabels[request.profile]}</Table.Td>
                <Table.Td>{describeDuration(request.duration)}</Table.Td>
                <Table.Td>{request.reason}</Table.Td>
                <Table.Td>{formatInstant(request.submittedAt)}</Table.Td>
                <Table.Td>
                  {request.approvalsReceived} of {request.policy.approvals}
                </Table.Td>
                <Table.Td>
                  <Button
                    size="xs"
                    variant="light"
                    component={Link}
                    to={`/requests/${request.id}`}
                  >
                    Review
                  </Button>
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      )}
    </Stack>
  );
}
