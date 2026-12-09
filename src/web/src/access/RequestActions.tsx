import {
  Alert,
  Button,
  Group,
  Modal,
  Stack,
  Text,
  Textarea,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import {
  accessKeys,
  approveRequest,
  cancelRequest,
  refuseRequest,
  relinquishGrant,
  revokeGrant,
  type AccessRequest,
  type RequestAction,
} from "../api/access";
import { errorMessage } from "../api/client";
import { profileLabels } from "../inventory/labels";

interface ActionDialog {
  button: string;
  color: string;
  variant: "filled" | "light" | "default";
  title: string;
  text: string;
  /** The text the action takes, if any; required ones refuse an empty text. */
  field: { label: string; required: boolean } | null;
  confirm: string;
  done: string;
  run: (id: string, text: string) => Promise<AccessRequest>;
}

const dialogs: Record<RequestAction, ActionDialog> = {
  approve: {
    button: "Approve",
    color: "green",
    variant: "filled",
    title: "Approve this request?",
    text: "Your approval counts once; the last approval the policy asks makes it a grant.",
    field: { label: "Comment", required: false },
    confirm: "Approve",
    done: "You approved the request.",
    run: (id, text) => approveRequest(id, text === "" ? null : text),
  },
  refuse: {
    button: "Refuse",
    color: "red",
    variant: "light",
    title: "Refuse this request?",
    text: "One refusal refuses it. Tell the requester why.",
    field: { label: "Comment", required: true },
    confirm: "Refuse",
    done: "You refused the request.",
    run: (id, text) => refuseRequest(id, text),
  },
  cancel: {
    button: "Cancel",
    color: "gray",
    variant: "default",
    title: "Cancel this request?",
    text: "It will no longer wait for a decision. You can ask again afterwards.",
    field: null,
    confirm: "Cancel the request",
    done: "The request is cancelled.",
    run: (id) => cancelRequest(id),
  },
  relinquish: {
    button: "Relinquish",
    color: "orange",
    variant: "light",
    title: "Give this access up?",
    text: "The grant ends now, before its end. You can ask again afterwards.",
    field: null,
    confirm: "Relinquish",
    done: "You gave the access up.",
    run: (id) => relinquishGrant(id),
  },
  revoke: {
    button: "Revoke",
    color: "red",
    variant: "light",
    title: "Revoke this grant?",
    text: "The grant ends now. Its requester is told, with your reason.",
    field: { label: "Reason", required: true },
    confirm: "Revoke",
    done: "The grant is revoked.",
    run: (id, text) => revokeGrant(id, text),
  },
};

const order: RequestAction[] = [
  "approve",
  "refuse",
  "cancel",
  "relinquish",
  "revoke",
];

/** The buttons for what the caller may do to a request now, as the host says (`actions`). */
export function RequestActions({
  request,
  only = order,
  size = "sm",
}: {
  request: AccessRequest;
  /** The actions offered here, among those the host allows. */
  only?: RequestAction[];
  size?: "xs" | "sm";
}) {
  const allowed = order.filter(
    (action) => request.actions.includes(action) && only.includes(action),
  );
  if (allowed.length === 0) {
    return null;
  }
  return (
    <Group gap="xs">
      {allowed.map((action) => (
        <ActionButton
          key={action}
          action={action}
          request={request}
          size={size}
        />
      ))}
    </Group>
  );
}

function ActionButton({
  action,
  request,
  size,
}: {
  action: RequestAction;
  request: AccessRequest;
  size: "xs" | "sm";
}) {
  const dialog = dialogs[action];
  const queryClient = useQueryClient();
  const [opened, setOpened] = useState(false);
  const [text, setText] = useState("");
  const [touched, setTouched] = useState(false);
  const run = useMutation({
    mutationFn: () => dialog.run(request.id, text.trim()),
    onSuccess: async (changed) => {
      setOpened(false);
      queryClient.setQueryData(accessKeys.request(changed.id), changed);
      await queryClient.invalidateQueries({ queryKey: accessKeys.all });
      notifications.show({ color: "green", message: dialog.done });
    },
  });
  const missing = dialog.field?.required === true && text.trim() === "";
  const close = () => {
    setOpened(false);
  };

  return (
    <>
      <Button
        size={size}
        color={dialog.color}
        variant={dialog.variant}
        onClick={() => {
          setText("");
          setTouched(false);
          run.reset();
          setOpened(true);
        }}
      >
        {dialog.button}
      </Button>
      <Modal opened={opened} onClose={close} title={dialog.title}>
        <form
          onSubmit={(event) => {
            event.preventDefault();
            setTouched(true);
            if (!missing) {
              run.mutate();
            }
          }}
          noValidate
        >
          <Stack>
            <Text size="sm">
              {profileLabels[request.profile]} access to {request.database.name}
              . {dialog.text}
            </Text>
            {dialog.field !== null && (
              <Textarea
                label={dialog.field.label}
                required={dialog.field.required}
                maxLength={1000}
                rows={3}
                value={text}
                onChange={(event) => {
                  setText(event.currentTarget.value);
                }}
                error={
                  touched && missing
                    ? `Give a ${dialog.field.label.toLowerCase()}.`
                    : null
                }
                data-autofocus
              />
            )}
            {run.isError && (
              <Alert color="red">{errorMessage(run.error)}</Alert>
            )}
            <Group justify="end">
              <Button variant="default" onClick={close}>
                Back
              </Button>
              <Button
                type="submit"
                color={dialog.color}
                loading={run.isPending}
              >
                {dialog.confirm}
              </Button>
            </Group>
          </Stack>
        </form>
      </Modal>
    </>
  );
}
