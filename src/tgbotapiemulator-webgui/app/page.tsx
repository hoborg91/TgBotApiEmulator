"use client"

import { useCallback, useEffect, useState } from "react"
import { createApiClient, createSessionByTokenAndSetActive } from "@/app/utils/api"
import { SessionList } from "@/app/components/SessionList"
import { Player } from "@/app/components/Player/Player"

export type TgSession = {
  id: { value: number }
  non_unique_name: string | null
  dtm_created: string
  dtm_last_updated: string
  bot_token_hash: string | null
  bot_name?: string | null
  is_active?: boolean
}

export type TgBot = {
  bot_token_hash: string
  session_count: number
}

export type OperatingMode = "RecordingProxy" | "Emulator"

export type SelectedSession =
  | { kind: "none" }
  | {
      kind: "real"
      sessionId: number
      sessionName: string
      dtm_created: string
      dtm_last_updated: string
      botTokenHash: string | null
      isActive?: boolean
    }
  | { kind: "mocked" }

export default function MainPage() {
  const [bots, setBots] = useState<TgBot[] | null | undefined>(undefined)
  const [sessionsError, setSessionsError] = useState<string | null>(null)
  const [operatingModes, setOperatingModes] = useState<Record<string, OperatingMode>>({})
  const [selected, setSelected] = useState<SelectedSession>({ kind: "none" })
  const [sessionListCollapsed, setSessionListCollapsed] = useState(false)

  useEffect(() => {
    if (typeof window === "undefined") {
      return
    }
    try {
      const raw = localStorage.getItem("tgbot-session-list-collapsed")
      setSessionListCollapsed(raw === "true")
    } catch {
      // Ignore storage quota/private-mode errors.
    }
  }, [])

  useEffect(() => {
    try {
      localStorage.setItem("tgbot-session-list-collapsed", String(sessionListCollapsed))
    } catch {
      // Ignore storage quota/private-mode errors.
    }
  }, [sessionListCollapsed])

  const loadSessions = useCallback(async () => {
    setSessionsError(null)
    setBots(undefined)
    const client = createApiClient()
    try {
      const { data, error } = await client.GET("/test/bots")
      if (error) {
        setBots(null)
        setSessionsError("Loading sessions failed")
        return
      }
      const botsList = (data ?? []) as TgBot[]
      setBots(botsList)

      const modes: Record<string, OperatingMode> = {}
      const hashes = [
        ...new Set(
          botsList.map((b) => b.bot_token_hash).filter((h): h is string => h !== null),
        ),
      ]
      await Promise.all(
        hashes.map(async (hash) => {
          const { data: modeData, error: modeError } = await client.GET(
            "/admin/operatingMode/hash/{botTokenHash}",
            { params: { path: { botTokenHash: hash } } },
          )
          if (!modeError && modeData) {
            modes[hash] = modeData as OperatingMode
          }
        }),
      )
      setOperatingModes(modes)
    } catch {
      setBots(null)
      setSessionsError("Loading sessions failed")
    }
  }, [])

  useEffect(() => {
    loadSessions()
  }, [loadSessions])

  const handleSelect = useCallback(
    async (sessionId: number, botTokenHash: string | null) => {
      if (botTokenHash === null) return
      const client = createApiClient()
      const { data, error } = await client.GET(
        "/test/bot/hash/{botTokenHash}/sessions",
        { params: { path: { botTokenHash } } },
      )
      if (error) {
        setSessionsError("Failed to load sessions")
        return
      }
      const sessionsList = (data ?? []) as TgSession[]
      const session = sessionsList.find((s) => s.id.value === sessionId)
      if (!session) return

      setSelected({
        kind: "real",
        sessionId,
        sessionName:
          session.non_unique_name ?? `Session #${session.id.value}`,
        dtm_created: session.dtm_created,
        dtm_last_updated: session.dtm_last_updated,
        botTokenHash: session.bot_token_hash,
        isActive: session.is_active,
      })
      setSessionsError(null)
    },
    [],
  )

  const handleSelectMocked = useCallback(() => {
    setSelected({ kind: "mocked" })
    setSessionsError(null)
  }, [])

  const handleCreateSession = useCallback(
    async (botTokenHash: string, name: string) => {
      const client = createApiClient()
      const { data, error } = await createSessionByTokenAndSetActive(client, botTokenHash, name)
      if (error) {
        setSessionsError("Failed to create session")
        return
      }
      setBots((prev) => {
        if (!prev) return prev
        return prev.map((b) =>
          b.bot_token_hash === botTokenHash
            ? { ...b, session_count: b.session_count + 1 }
            : b,
        )
      })
    },
    [],
  )

  const handleSetActive = useCallback(
    (sessionId: number, botTokenHash: string | null) => {
      setBots((prev) => {
        if (!prev) return prev
        return prev.map((b) =>
          b.bot_token_hash === botTokenHash
            ? { ...b }
            : b,
        )
      })
    },
    [],
  )

  const handleRename = useCallback(
    (_sessionId: number, _newName: string) => {
      // Renaming individual sessions is not supported at bot level.
    },
    [],
  )

  const handleDeleteSession = useCallback(
    async (_sessionId: number) => {
      // Deleting individual sessions is not supported at bot level.
    },
    [],
  )

  const handleToggleOperatingMode = useCallback(
    async (botTokenHash: string, targetMode: OperatingMode) => {
      const client = createApiClient()
      const { error } = await client.PUT("/admin/operatingMode/hash/{botTokenHash}/{operatingMode}", {
        params: { path: { botTokenHash, operatingMode: targetMode } },
      })
      if (error) {
        setSessionsError("Failed to switch operating mode")
        return
      }
      setOperatingModes((prev) => ({ ...prev, [botTokenHash]: targetMode }))
      setSessionsError(null)
    },
    [],
  )

  const isLoading = bots === undefined

  return (
    <div className="flex flex-1 overflow-hidden">
      <SessionList
        bots={bots}
        sessionsError={sessionsError}
        isLoading={isLoading}
        onSelect={handleSelect}
        onSelectMocked={handleSelectMocked}
        onCreateSession={handleCreateSession}
        onReload={loadSessions}
        collapsed={sessionListCollapsed}
        onToggleCollapse={setSessionListCollapsed}
        operatingModes={operatingModes}
        onToggleOperatingMode={handleToggleOperatingMode}
      />
      <Player
        session={selected.kind === "none" ? null : selected}
        onRename={handleRename}
        onDeleteSession={handleDeleteSession}
        onSetActive={handleSetActive}
      />
    </div>
  )
}
