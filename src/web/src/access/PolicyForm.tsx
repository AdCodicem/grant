import { Alert, Button, Group, Radio, Select, Stack } from "@mantine/core";
import { useForm } from "@mantine/form";

import type { Policy } from "../api/access";
import { errorMessage, isStaleVersion } from "../api/client";
import type { AccessProfile } from "../api/inventory";
import { StaleVersionAlert } from "../components/StaleVersionAlert";
import { profileOrder } from "../inventory/labels";
import { DurationInput } from "./DurationInput";
import {
  durationError,
  durationValue,
  formatDuration,
  maximumMinutes,
  minutesOf,
  parseDuration,
  type DurationValue,
} from "./durations";
import { upToLabels } from "./labels";

interface PolicyFormValues {
  approvals: string;
  maxDuration: DurationValue;
  autoUpTo: AccessProfile | "never";
  autoMaxDuration: DurationValue;
}

/** Edits a policy: approvals, longest duration, and when it approves alone. */
export function PolicyForm({
  policy,
  what,
  saving,
  error,
  onSave,
  onCancel,
  reloading,
  reloadError,
  onReload,
}: {
  policy: Policy;
  /** What the policy is, for the stale-version message: "this database's policy". */
  what: string;
  saving: boolean;
  error: unknown;
  onSave: (policy: Policy) => void;
  onCancel: () => void;
  /** Whether the latest policy is being read after a stale save. */
  reloading: boolean;
  reloadError: unknown;
  /** Reads the latest policy; the form starts again from it. */
  onReload: () => void;
}) {
  const form = useForm<PolicyFormValues>({
    initialValues: {
      approvals: String(policy.approvals),
      maxDuration: durationValue(parseDuration(policy.maxDuration)),
      autoUpTo: policy.autoApproval?.upTo ?? "never",
      autoMaxDuration: durationValue(
        parseDuration(policy.autoApproval?.maxDuration ?? "1.00:00:00"),
      ),
    },
    validate: {
      maxDuration: (value) => durationError(minutesOf(value), maximumMinutes),
      autoMaxDuration: (value, values) => {
        if (values.autoUpTo === "never") {
          return null;
        }
        const longest = minutesOf(values.maxDuration);
        const minutes = minutesOf(value);
        if (!Number.isNaN(longest) && minutes > longest) {
          return "No longer than the longest duration.";
        }
        return durationError(minutes, maximumMinutes);
      },
    },
  });

  const submit = (values: PolicyFormValues) => {
    onSave({
      approvals: Number(values.approvals),
      maxDuration: formatDuration(minutesOf(values.maxDuration)),
      autoApproval:
        values.autoUpTo === "never"
          ? null
          : {
              upTo: values.autoUpTo,
              maxDuration: formatDuration(minutesOf(values.autoMaxDuration)),
            },
    });
  };

  return (
    <form onSubmit={form.onSubmit(submit)} noValidate>
      <Stack gap="sm">
        <Radio.Group
          label="Approvals"
          description="How many different owners approve a request; never its requester."
          {...form.getInputProps("approvals")}
        >
          <Group mt={6}>
            <Radio value="1" label="One owner" />
            <Radio value="2" label="Two owners" />
          </Group>
        </Radio.Group>
        <DurationInput
          label="Longest duration"
          description="From 15 minutes to 90 days."
          value={form.values.maxDuration}
          onChange={(value) => {
            form.setFieldValue("maxDuration", value);
          }}
          error={form.errors.maxDuration}
        />
        <Select
          label="Approved by the policy alone"
          description="Up to which profile the policy approves a request without an owner."
          allowDeselect={false}
          data={[
            { value: "never", label: "Never" },
            ...profileOrder.map((profile) => ({
              value: profile,
              label: upToLabels[profile],
            })),
          ]}
          {...form.getInputProps("autoUpTo")}
        />
        {form.values.autoUpTo !== "never" && (
          <DurationInput
            label="Longest duration approved alone"
            value={form.values.autoMaxDuration}
            onChange={(value) => {
              form.setFieldValue("autoMaxDuration", value);
            }}
            error={form.errors.autoMaxDuration}
          />
        )}
        {error !== null && isStaleVersion(error) && (
          <StaleVersionAlert
            title={`Someone else changed ${what}`}
            reloadLabel="Reload the latest policy"
            reloading={reloading}
            onReload={onReload}
          >
            It changed since you started editing it, so your change was not
            saved. Your values are still above: reload the latest policy, then
            make your change again.
          </StaleVersionAlert>
        )}
        {error !== null && !isStaleVersion(error) && (
          <Alert color="red">{errorMessage(error)}</Alert>
        )}
        {reloadError !== null && (
          <Alert color="red">{errorMessage(reloadError)}</Alert>
        )}
        <Group>
          <Button type="submit" size="xs" loading={saving}>
            Save the policy
          </Button>
          <Button size="xs" variant="default" onClick={onCancel}>
            Cancel
          </Button>
        </Group>
      </Stack>
    </form>
  );
}
