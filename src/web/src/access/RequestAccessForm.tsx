import {
  Alert,
  Button,
  Card,
  Group,
  Loader,
  Radio,
  Stack,
  Text,
  TextInput,
  Textarea,
} from "@mantine/core";
import { useForm } from "@mantine/form";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate } from "react-router";

import {
  accessKeys,
  getDatabasePolicy,
  submitRequest,
  type DatabasePolicy,
} from "../api/access";
import { errorMessage } from "../api/client";
import type { AccessProfile, DatabaseDetails } from "../api/inventory";
import { profileDescriptions, profileLabels } from "../inventory/labels";
import { DurationInput } from "./DurationInput";
import {
  approvesAlone,
  describeDuration,
  durationError,
  durationValue,
  formatDuration,
  minutesOf,
  parseDuration,
  type DurationValue,
} from "./durations";
import { PolicySummary } from "./PolicySummary";
import { policyName } from "./labels";

/** How far ahead a request may start: 30 days. */
const maxDaysAhead = 30;
const dayMilliseconds = 86_400_000;

interface RequestFormValues {
  profile: AccessProfile;
  duration: DurationValue;
  when: "approval" | "later";
  start: string;
  reason: string;
}

/**
 * Asks for access to a database, showing the policy that will decide the request. Whoever may
 * change that policy (the database's owners, inventory administrators) is never approved by it
 * alone: `mayChangePolicy` says so.
 */
export function RequestAccessForm({
  database,
  mayChangePolicy,
  onCancel,
}: {
  database: DatabaseDetails;
  mayChangePolicy: boolean;
  onCancel: () => void;
}) {
  const policy = useQuery({
    queryKey: accessKeys.databasePolicy(database.id),
    queryFn: () => getDatabasePolicy(database.id),
  });

  if (policy.isPending) {
    return <Loader aria-label="Loading the policy" />;
  }
  if (policy.isError) {
    return (
      <Alert color="red" title="The database's policy could not be read">
        {errorMessage(policy.error)}
      </Alert>
    );
  }
  return (
    <RequestForm
      database={database}
      policy={policy.data}
      mayChangePolicy={mayChangePolicy}
      onCancel={onCancel}
    />
  );
}

function RequestForm({
  database,
  policy,
  mayChangePolicy,
  onCancel,
}: {
  database: DatabaseDetails;
  policy: DatabasePolicy;
  mayChangePolicy: boolean;
  onCancel: () => void;
}) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const longest = parseDuration(policy.maxDuration);
  const form = useForm<RequestFormValues>({
    initialValues: {
      profile: database.profiles[0] ?? "read",
      duration: durationValue(Math.min(60, longest)),
      when: "approval",
      start: "",
      reason: "",
    },
    validate: {
      duration: (value) => durationError(minutesOf(value), longest),
      start: (value, values) =>
        values.when === "approval" ? null : startError(value),
      reason: (value) =>
        value.trim() === "" ? "Say why you need this access." : null,
    },
  });
  const submit = useMutation({
    mutationFn: (values: RequestFormValues) =>
      submitRequest({
        databaseId: database.id,
        profile: values.profile,
        duration: formatDuration(minutesOf(values.duration)),
        reason: values.reason.trim(),
        start:
          values.when === "later" ? new Date(values.start).toISOString() : null,
      }),
    onSuccess: async (request) => {
      queryClient.setQueryData(accessKeys.request(request.id), request);
      await queryClient.invalidateQueries({ queryKey: accessKeys.all });
      notifications.show({
        color: "green",
        message:
          request.status === "approved"
            ? "The policy approved your request at once."
            : "Your request waits for an owner's approval.",
      });
      await navigate(`/requests/${request.id}`);
    },
  });

  const minutes = minutesOf(form.values.duration);
  const withinBounds = durationError(minutes, longest) === null;
  const policyWouldApprove =
    withinBounds && approvesAlone(policy, form.values.profile, minutes);
  const atOnce = policyWouldApprove && !mayChangePolicy;
  const [{ min, max }] = useState(startBounds);

  return (
    <form
      onSubmit={form.onSubmit((values) => {
        submit.mutate(values);
      })}
      noValidate
    >
      <Stack gap="sm">
        <Radio.Group
          label="Profile"
          required
          {...form.getInputProps("profile")}
        >
          <Stack gap={6} mt={6}>
            {database.profiles.map((profile) => (
              <Radio
                key={profile}
                value={profile}
                label={profileLabels[profile]}
                description={profileDescriptions[profile]}
              />
            ))}
          </Stack>
        </Radio.Group>
        <DurationInput
          label="Duration"
          description={`At most ${describeDuration(longest)}, by the policy.`}
          value={form.values.duration}
          onChange={(value) => {
            form.setFieldValue("duration", value);
          }}
          error={form.errors.duration}
        />
        <Radio.Group label="Start" {...form.getInputProps("when")}>
          <Group mt={6}>
            <Radio value="approval" label="When approved" />
            <Radio value="later" label="Later" />
          </Group>
        </Radio.Group>
        {form.values.when === "later" && (
          <TextInput
            type="datetime-local"
            label="Starts at"
            description={`Up to ${String(maxDaysAhead)} days ahead, in your time zone.`}
            min={min}
            max={max}
            required
            {...form.getInputProps("start")}
          />
        )}
        <Textarea
          label="Reason"
          description="A ticket, an incident, what you need to do."
          required
          maxLength={1000}
          rows={3}
          {...form.getInputProps("reason")}
        />

        <Card withBorder bg="var(--mantine-color-default-hover)">
          <Stack gap="xs">
            <Text fw={500}>
              {policyName(policy.source, policy.environmentKind)} decides it
            </Text>
            <PolicySummary policy={policy} />
            {withinBounds && (
              <Text c={atOnce ? "green" : "dimmed"} size="sm">
                {atOnce
                  ? "The policy approves this request at once."
                  : policy.approvals === 1
                    ? "This request waits for an owner's approval."
                    : `This request waits for ${String(policy.approvals)} owners' approvals.`}
              </Text>
            )}
            {policyWouldApprove && mayChangePolicy && (
              <Text c="dimmed" size="sm">
                You may change this policy, so it never approves your own
                requests alone: another owner decides.
              </Text>
            )}
          </Stack>
        </Card>

        {submit.isError && (
          <Alert color="red" title="The request was not submitted">
            {errorMessage(submit.error)}
          </Alert>
        )}
        <Group justify="end">
          <Button variant="default" onClick={onCancel}>
            Back
          </Button>
          <Button type="submit" loading={submit.isPending}>
            Submit the request
          </Button>
        </Group>
      </Stack>
    </form>
  );
}

/** Why a typed start is not one a request may name, or null when it is. */
function startError(value: string): string | null {
  const start = value === "" ? Number.NaN : new Date(value).getTime();
  if (Number.isNaN(start)) {
    return "Give the start.";
  }
  const now = Date.now();
  if (start <= now || start > now + maxDaysAhead * dayMilliseconds) {
    return `A start is ahead, at most ${String(maxDaysAhead)} days.`;
  }
  return null;
}

/** The local date-time bounds of a start: from now to 30 days ahead, as the input takes them. */
function startBounds(): { min: string; max: string } {
  const now = new Date();
  const ahead = new Date(now.getTime() + maxDaysAhead * dayMilliseconds);
  return { min: localDateTime(now), max: localDateTime(ahead) };
}

function localDateTime(instant: Date): string {
  const offset = instant.getTimezoneOffset() * 60_000;
  return new Date(instant.getTime() - offset).toISOString().slice(0, 16);
}
