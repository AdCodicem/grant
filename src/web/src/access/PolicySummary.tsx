import { SimpleGrid } from "@mantine/core";

import type { Policy } from "../api/access";
import { Field } from "../components/Field";
import { describeDuration } from "./durations";
import { describeApprovals, describeAutoApproval } from "./labels";

/** What a policy asks: approvals, longest duration, and when it approves alone. */
export function PolicySummary({ policy }: { policy: Policy }) {
  return (
    <SimpleGrid cols={{ base: 1, sm: 3 }} spacing="sm">
      <Field label="Approvals">
        {describeApprovals(policy.approvals)}, never the requester
      </Field>
      <Field label="Longest duration">
        {describeDuration(policy.maxDuration)}
      </Field>
      <Field label="Approved by the policy alone">
        {describeAutoApproval(policy)}
      </Field>
    </SimpleGrid>
  );
}
