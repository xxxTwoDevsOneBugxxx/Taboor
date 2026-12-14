import { useTranslation } from 'react-i18next'
import {
  SettingsContextPanel
  
} from '#/components/settings'
import type {SettingsContextPolicyItem} from '#/components/settings';
import type { SupportSettingsDto } from '../../types/support-types'
import {
  DAY_KEYS,
  parseHolidaysJson,
  parseSlaTargetsJson,
  parseWorkingHoursJson
  
} from './support-settings-config'
import type {SupportSettingsSectionId} from './support-settings-config';

interface SupportSettingsContextSummaryProps {
  sectionId: SupportSettingsSectionId
  persisted: SupportSettingsDto
  isDirty: boolean
}

export function SupportSettingsContextSummary({
  sectionId,
  persisted,
  isDirty,
}: SupportSettingsContextSummaryProps) {
  const { t } = useTranslation('support')

  const boolState = (val: boolean) =>
    val ? t('settings.common.enabled') : t('settings.common.disabled')

  let aboutDescription = ''
  let policies: SettingsContextPolicyItem[] = []
  let notes: string[] = []

  switch (sectionId) {
    case 'general': {
      aboutDescription = t('settings.context.generalAbout')
      policies = [
        {
          label: t('settings.context.generalPolicy1', {
            hours: persisted.autoCloseResolvedHours,
          }),
        },
        {
          label: t('settings.context.generalPolicy2', {
            days: persisted.archiveAfterClosedDays,
          }),
        },
        {
          label: t('settings.context.generalPolicy3', {
            days: persisted.attachmentRetentionDays,
          }),
        },
      ]
      notes = [
        t('settings.context.generalNote1'),
        t('settings.context.generalNote2'),
        t('settings.context.generalNote3'),
      ]
      break
    }
    case 'sla': {
      const targets = parseSlaTargetsJson(persisted.slaTargetsJson)
      aboutDescription = t('settings.context.slaAbout')
      policies = [
        {
          label: t('settings.context.slaPolicy1', {
            percent: persisted.slaWarningThresholdPercent,
          }),
        },
        {
          label: t('settings.context.slaPolicy2', {
            first: targets.Urgent.firstResponseMinutes,
            res: targets.Urgent.resolutionMinutes,
          }),
        },
        {
          label: t('settings.context.slaPolicy3', {
            first: targets.High.firstResponseMinutes,
            res: targets.High.resolutionMinutes,
          }),
        },
      ]
      notes = [
        t('settings.context.slaNote1'),
        t('settings.context.slaNote2'),
      ]
      break
    }
    case 'working-hours': {
      const wh = parseWorkingHoursJson(persisted.workingHoursJson)
      const workingCount = DAY_KEYS.filter((d) => wh[d].isWorkingDay).length
      const holidayCount = parseHolidaysJson(persisted.holidaysJson).length
      aboutDescription = t('settings.context.workingHoursAbout')
      policies = [
        {
          label: t('settings.context.whPolicy1', { tz: persisted.timezoneId }),
        },
        {
          label: t('settings.context.whPolicy2', { count: workingCount }),
        },
        {
          label: t('settings.context.whPolicy3', { count: holidayCount }),
        },
      ]
      notes = [t('settings.context.whNote1'), t('settings.context.whNote2')]
      break
    }
    case 'assignment': {
      aboutDescription = t('settings.context.assignmentAbout')
      policies = [
        {
          label: t('settings.context.assignPolicy1', {
            state: boolState(persisted.autoAssignmentEnabled),
          }),
        },
        {
          label: t('settings.context.assignPolicy2', {
            state: boolState(persisted.autoEscalationEnabled),
          }),
        },
      ]
      notes = [
        t('settings.context.assignNote1'),
        t('settings.context.assignNote2'),
      ]
      break
    }
    case 'notifications': {
      aboutDescription = t('settings.context.notificationsAbout')
      policies = [
        {
          label: t('settings.context.notifPolicy1', {
            state: boolState(persisted.inAppNotificationsEnabled),
          }),
        },
        {
          label: t('settings.context.notifPolicy2', {
            state: boolState(persisted.emailNotificationsEnabled),
          }),
        },
        {
          label: t('settings.context.notifPolicy3', {
            state: boolState(persisted.suppressEmailWhenViewing),
          }),
        },
      ]
      notes = [t('settings.context.notifNote1')]
      break
    }
    case 'attachments': {
      aboutDescription = t('settings.context.attachmentsAbout')
      policies = [
        {
          label: t('settings.context.attPolicy1', {
            mb: persisted.maxImageMb,
            docMb: persisted.maxDocumentMb,
          }),
        },
        {
          label: t('settings.context.attPolicy2', {
            vidMb: persisted.maxVideoMb,
            audMb: persisted.maxAudioMb,
          }),
        },
        {
          label: t('settings.context.attPolicy3', {
            count: persisted.maxAttachmentsPerMessage,
          }),
        },
      ]
      notes = [t('settings.context.attNote1')]
      break
    }
    case 'temp-access': {
      aboutDescription = t('settings.context.tempAccessAbout')
      policies = [
        {
          label: t('settings.context.taPolicy1', {
            hours: persisted.maxTempAccessHours,
          }),
        },
      ]
      notes = [t('settings.context.taNote1'), t('settings.context.taNote2')]
      break
    }
    case 'feedback': {
      aboutDescription = t('settings.context.feedbackAbout')
      policies = [
        {
          label: t('settings.context.fbPolicy1', {
            state: boolState(persisted.csatEnabled),
          }),
        },
        {
          label: t('settings.context.fbPolicy2', {
            days: persisted.csatWindowDays,
          }),
        },
      ]
      notes = [t('settings.context.fbNote1')]
      break
    }
    case 'abuse': {
      aboutDescription = t('settings.context.abuseAbout')
      policies = [
        {
          label: t('settings.context.abusePolicy1', {
            daily: persisted.maxNewTicketsPerDay,
            active: persisted.maxSimultaneousActiveTickets,
          }),
        },
        {
          label: t('settings.context.abusePolicy2', {
            rate: persisted.maxMessagesPerMinute,
          }),
        },
        {
          label: t('settings.context.abusePolicy3', {
            subj: persisted.maxSubjectLength,
            msg: persisted.maxMessageLength,
          }),
        },
      ]
      notes = [t('settings.context.abuseNote1')]
      break
    }
    default:
      return null
  }

  return (
    <SettingsContextPanel
      aboutTitle={t('settings.context.aboutTitle')}
      aboutDescription={aboutDescription}
      policiesTitle={t('settings.context.policiesTitle')}
      policies={policies}
      hasDraftChanges={isDirty}
      unsavedBadgeLabel={t('settings.context.unsavedBadge')}
      notesTitle={t('settings.context.notesTitle')}
      notes={notes}
    />
  )
}
