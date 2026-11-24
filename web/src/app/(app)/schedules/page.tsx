"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { Button, ErrorText, PageHeader, Table, Td, EmptyState } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { useCan } from "@/lib/auth";
import { fmtDate } from "@/lib/format";
import type { Schedule } from "@/lib/types";

export default function SchedulesPage() {
  const canEdit = useCan("Editor");
  const queryClient = useQueryClient();
  const schedules = useQuery({ queryKey: ["schedules"], queryFn: () => api.get<Schedule[]>("/schedules") });

  const toggle = useMutation({
    mutationFn: (s: Schedule) => api.post(`/schedules/${s.flowId}/${s.isActive ? "pause" : "resume"}`),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ["schedules"] }),
  });

  return (
    <>
      <PageHeader title="Schedules" description="Flows that start on a schedule. Pausing a schedule deactivates its flow until you resume it." />
      <ErrorText>{[schedules.error, toggle.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>
      <Table head={["Flow", "Schedule", "If still running", "Next runs", ""]}>
        {schedules.data?.map((s) => (
          <tr key={s.flowId} data-testid="schedule-row">
            <Td><Link href={`/flows/${s.flowId}`} className="font-medium text-ink underline-offset-4 hover:text-pipe hover:underline">{s.flowName}</Link></Td>
            <Td>
              <code className="rounded bg-chalk px-1.5 py-0.5 font-mono text-[13px]">{s.cron}</code>
              <span className="ml-2 text-[13px] text-ink-faint">{s.timeZone}</span>
            </Td>
            <Td className="text-ink-soft">{s.overlap === "queue" ? "Queue the next run" : "Skip the next run"}</Td>
            <Td>
              {s.error ? (
                <span className="text-[13px] text-signal">{s.error}</span>
              ) : s.isActive ? (
                <ol className="space-y-0.5 text-[13px] tabular-nums text-ink-soft">
                  {s.nextRuns.slice(0, 3).map((r, i) => (
                    <li key={r} className={i === 0 ? "font-medium text-ink" : undefined}>{fmtDate(r)}</li>
                  ))}
                </ol>
              ) : (
                <span className="inline-flex items-center gap-1.5 text-[13px] font-medium text-ink-soft">
                  <span aria-hidden className="h-2 w-2 rounded-full bg-brass" />
                  Paused
                </span>
              )}
            </Td>
            <Td className="text-right">
              {canEdit && <Button onClick={() => toggle.mutate(s)}>{s.isActive ? "Pause" : "Resume"}</Button>}
            </Td>
          </tr>
        ))}
      </Table>
      {schedules.isSuccess && schedules.data.length === 0 && (
        <EmptyState title="No schedules yet">
          Add a Schedule trigger to a flow, publish it and activate it. Its next runs show up here.
        </EmptyState>
      )}
    </>
  );
}
