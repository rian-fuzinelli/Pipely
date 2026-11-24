import {
  Box, Clock, File, Folder, Globe, Hash, Mail, MessageSquare, Pencil, Play, Send, Split, Table, Terminal, Webhook,
  type LucideIcon,
} from "lucide-react";

/** Catalog icon names (from each node's [PipelyNode(Icon = ...)]) to drawn icons. Plugins fall back to a box. */
const icons: Record<string, LucideIcon> = {
  clock: Clock,
  discord: MessageSquare,
  file: File,
  folder: Folder,
  globe: Globe,
  mail: Mail,
  pencil: Pencil,
  play: Play,
  send: Send,
  slack: Hash,
  split: Split,
  table: Table,
  terminal: Terminal,
  webhook: Webhook,
};

export const nodeIcon = (name: string | undefined): LucideIcon => (name && icons[name]) || Box;
