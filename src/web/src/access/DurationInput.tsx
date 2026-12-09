import { NativeSelect, NumberInput } from "@mantine/core";
import type { ReactNode } from "react";

import type { DurationUnit, DurationValue } from "./durations";

/** A duration typed in hours or days; the form converts it to whole minutes. */
export function DurationInput({
  label,
  description,
  value,
  onChange,
  error,
}: {
  label: string;
  description?: string;
  value: DurationValue;
  onChange: (value: DurationValue) => void;
  error?: ReactNode;
}) {
  return (
    <NumberInput
      label={label}
      description={description}
      min={0}
      decimalScale={2}
      allowNegative={false}
      hideControls
      value={value.amount}
      onChange={(amount) => {
        onChange({ ...value, amount });
      }}
      error={error}
      rightSectionWidth={96}
      rightSectionPointerEvents="all"
      rightSection={
        <NativeSelect
          aria-label={`${label} unit`}
          variant="unstyled"
          w={96}
          rightSectionWidth={28}
          styles={{ input: { paddingInlineStart: 12, fontWeight: 500 } }}
          data={[
            { value: "hours", label: "hours" },
            { value: "days", label: "days" },
          ]}
          value={value.unit}
          onChange={(event) => {
            onChange({
              ...value,
              unit: event.currentTarget.value as DurationUnit,
            });
          }}
        />
      }
    />
  );
}
