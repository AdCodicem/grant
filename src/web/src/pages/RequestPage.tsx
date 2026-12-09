import {
  Alert,
  Anchor,
  Card,
  Group,
  Loader,
  SimpleGrid,
  Stack,
  Text,
  Timeline,
  Title,
} from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { Link, useParams } from "react-router";

import { describeDuration } from "../access/durations";
import { PolicySummary } from "../access/PolicySummary";
import { RequestActions } from "../access/RequestActions";
import { RequestStateBadge } from "../access/RequestStateBadge";
import {
  eventLabels,
  grantStateLabels,
  policyName,
  statusLabels,
} from "../access/labels";
import { accessKeys, getRequest, type AccessRequest } from "../api/access";
import { ApiError, errorMessage } from "../api/client";
import { Field } from "../components/Field";
import { formatInstant } from "../format";
import { KindBadge } from "../inventory/KindBadge";
import { profileLabels } from "../inventory/labels";
import { PersonName } from "../people/PersonName";
import { usePeople } from "../people/usePeople";

/** One request: its details, the policy that judged it, its grant, its history, and what the user may do. */
export function RequestPage() {
  const { id = "" } = useParams();
  const request = useQuery({
    queryKey: accessKeys.request(id),
    queryFn: () => getRequest(id),
  });

  if (request.isPending) {
    return <Loader aria-label="Loading the request" />;
  }
  if (request.isError) {
    const notFound =
      request.error instanceof ApiError && request.error.status === 404;
    return (
      <Alert
        color={notFound ? "yellow" : "red"}
        title={notFound ? "No such request" : "The request could not be read"}
      >
        {notFound
          ? "It does not exist, or it is not one you may see."
          : errorMessage(request.error)}
      </Alert>
    );
  }
  return <RequestView request={request.data} />;
}

function RequestView({ request }: { request: AccessRequest }) {
  const people = usePeople([
    request.requester,
    ...request.history.map((event) => event.actor),
  ]);
  const grant = request.grant;

  return (
    <Stack gap="md" maw={960}>
      <Group justify="space-between" align="start">
        <Stack gap={4}>
          <Group gap="xs">
            <Title order={1}>
              {profileLabels[request.profile]} access to {request.database.name}
            </Title>
            <RequestStateBadge request={request} />
          </Group>
          <Group gap="xs">
            <Anchor component={Link} to={`/databases/${request.database.id}`}>
              {request.database.name}
            </Anchor>
            <KindBadge kind={request.database.environmentKind} />
          </Group>
        </Stack>
        <RequestActions request={request} />
      </Group>

      <Card withBorder>
        <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="sm">
          <Field label="Requester">
            <PersonName
              subject={request.requester}
              person={people.get(request.requester)}
            />
          </Field>
          <Field label="Status">{statusLabels[request.status].label}</Field>
          <Field label="Profile">{profileLabels[request.profile]}</Field>
          <Field label="Duration">{describeDuration(request.duration)}</Field>
          <Field label="Start">
            {request.start === null
              ? "When approved"
              : formatInstant(request.start)}
          </Field>
          <Field label="Submitted">{formatInstant(request.submittedAt)}</Field>
          <Field label="Reason">{request.reason}</Field>
          {request.status === "pending" && (
            <Field label="Approvals">
              {request.approvalsReceived} of {request.policy.approvals}, lapses{" "}
              {formatInstant(request.lapsesAt)} if no one decides it
            </Field>
          )}
        </SimpleGrid>
      </Card>

      {grant !== null && (
        <Card withBorder>
          <Stack gap="sm">
            <Title order={2} size="h4">
              Grant
            </Title>
            <SimpleGrid cols={{ base: 1, sm: 3 }} spacing="sm">
              <Field label="State">{grantStateLabels[grant.state].label}</Field>
              <Field label="Starts">{formatInstant(grant.start)}</Field>
              <Field label="Ends">{formatInstant(grant.end)}</Field>
              {grant.closedAt !== null && (
                <Field label="Ended">{formatInstant(grant.closedAt)}</Field>
              )}
            </SimpleGrid>
          </Stack>
        </Card>
      )}

      <Card withBorder>
        <Stack gap="sm">
          <Title order={2} size="h4">
            Policy
          </Title>
          <Text size="sm" c="dimmed">
            {policyName(
              request.policy.source,
              request.database.environmentKind,
            )}
            , as it stood when the request was submitted.
          </Text>
          <PolicySummary policy={request.policy} />
        </Stack>
      </Card>

      <Card withBorder>
        <Stack gap="sm">
          <Title order={2} size="h4">
            History
          </Title>
          <Timeline bulletSize={14} lineWidth={2}>
            {request.history.map((event, index) => (
              <Timeline.Item
                key={`${event.kind}-${String(index)}`}
                title={eventLabels[event.kind]}
              >
                <Text size="sm" c="dimmed">
                  {formatInstant(event.at)}
                  {" · "}
                  {event.actor === null ? (
                    "Grant"
                  ) : (
                    <PersonName
                      subject={event.actor}
                      person={people.get(event.actor)}
                    />
                  )}
                </Text>
                {event.comment !== null && (
                  <Text size="sm">{event.comment}</Text>
                )}
              </Timeline.Item>
            ))}
          </Timeline>
        </Stack>
      </Card>
    </Stack>
  );
}
