"use client";

import { use } from "react";
import { FlowEditor } from "@/components/editor/FlowEditor";

export default function FlowEditorPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  return <FlowEditor flowId={id} />;
}
