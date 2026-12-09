import * as React from 'react'
import {
  Building2Icon,
  CheckIcon,
  CreditCardIcon,
  InfoIcon,
  UserIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '#/components/ui/alert-dialog'
import { Button } from '#/components/ui/button'
import { Checkbox } from '#/components/ui/checkbox'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Spinner } from '#/components/ui/spinner'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Textarea } from '#/components/ui/textarea'
import { usePlans } from '#/feature/plans/hooks/use-plans'
import { useCreateTenant } from '../hooks/use-tenants'
import { normalizeBillingCycle } from '../types/tenant-types'
import type { BillingCycle, BusinessCategory } from '../types/tenant-types'
import { ExistingUserCombobox } from './ExistingUserCombobox'
import { TenantLogoField } from './TenantLogoField'

interface CreateTenantWizardDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  canAssignSubscription: boolean
}

const CATEGORIES: BusinessCategory[] = [
  'Healthcare',
  'Banking',
  'Telecommunications',
  'Government',
  'Retail',
  'Restaurants',
  'Other',
]

export function CreateTenantWizardDialog({
  open,
  onOpenChange,
  canAssignSubscription,
}: CreateTenantWizardDialogProps) {
  const { t } = useTranslation('tenants')
  const createMutation = useCreateTenant()

  const [step, setStep] = React.useState<1 | 2 | 3>(1)
  const [confirmDiscardOpen, setConfirmDiscardOpen] = React.useState(false)
  const [stepError, setStepError] = React.useState<string | null>(null)

  // Step 1 — Company Info
  const [logoUrl, setLogoUrl] = React.useState<string | null>(null)
  const [name, setName] = React.useState('')
  const [category, setCategory] = React.useState<BusinessCategory>('Healthcare')
  const [contactEmail, setContactEmail] = React.useState('')
  const [contactPhone, setContactPhone] = React.useState('')
  const [description, setDescription] = React.useState('')
  const [headquartersAddress, setHeadquartersAddress] = React.useState('')
  const [websiteUrl, setWebsiteUrl] = React.useState('')

  // Step 2 — Owner
  const [ownerMode, setOwnerMode] = React.useState<'existing' | 'invite'>('invite')
  const [existingOwnerUserId, setExistingOwnerUserId] = React.useState('')
  const [ownerFullName, setOwnerFullName] = React.useState('')
  const [ownerEmail, setOwnerEmail] = React.useState('')
  const [ownerPhone, setOwnerPhone] = React.useState('')
  const [ownerJobTitle, setOwnerJobTitle] = React.useState('')

  // Step 3 — Subscription
  const [assignSubscription, setAssignSubscription] = React.useState(canAssignSubscription)
  const [planId, setPlanId] = React.useState<string>('')
  const [billingCycle, setBillingCycle] = React.useState<BillingCycle>('Monthly')
  const [isTrial, setIsTrial] = React.useState(true)
  const [trialDays, setTrialDays] = React.useState('14')

  const { data: plansData } = usePlans({ onlyActivated: true, pageSize: 50 })
  const activePlans = plansData?.items ?? []

  const selectedPlan = activePlans.find((p) => String(p.id) === planId)
  const monthlySupported =
    !selectedPlan ||
    selectedPlan.prices.some(
      (pr) => pr.isActive && normalizeBillingCycle(pr.billingCycle) === 'Monthly',
    )
  const yearlySupported =
    !selectedPlan ||
    selectedPlan.prices.some(
      (pr) => pr.isActive && normalizeBillingCycle(pr.billingCycle) === 'Yearly',
    )
  const selectedPrice = selectedPlan?.prices.find(
    (pr) => pr.isActive && normalizeBillingCycle(pr.billingCycle) === billingCycle,
  )

  const resetAll = React.useCallback(() => {
    setStep(1)
    setStepError(null)
    setLogoUrl(null)
    setName('')
    setCategory('Healthcare')
    setContactEmail('')
    setContactPhone('')
    setDescription('')
    setHeadquartersAddress('')
    setWebsiteUrl('')
    setOwnerMode('invite')
    setExistingOwnerUserId('')
    setOwnerFullName('')
    setOwnerEmail('')
    setOwnerPhone('')
    setOwnerJobTitle('')
    setAssignSubscription(canAssignSubscription)
    setPlanId('')
    setBillingCycle('Monthly')
    setIsTrial(true)
    setTrialDays('14')
  }, [canAssignSubscription])

  const isDirty =
    Boolean(name.trim()) ||
    Boolean(contactEmail.trim()) ||
    Boolean(contactPhone.trim()) ||
    Boolean(logoUrl) ||
    Boolean(ownerFullName.trim()) ||
    Boolean(ownerEmail.trim()) ||
    Boolean(existingOwnerUserId)

  const handleRequestClose = (nextOpen: boolean) => {
    if (nextOpen) {
      onOpenChange(true)
      return
    }
    if (createMutation.isPending) return
    if (isDirty) {
      setConfirmDiscardOpen(true)
      return
    }
    resetAll()
    onOpenChange(false)
  }

  const validateStep1 = (): boolean => {
    if (!name.trim()) {
      setStepError(t('validation.nameRequired'))
      return false
    }
    if (category === 'Unspecified') {
      setStepError(t('validation.categoryRequired'))
      return false
    }
    if (!contactEmail.trim() || !contactEmail.includes('@')) {
      setStepError(t('validation.emailInvalid'))
      return false
    }
    if (!contactPhone.trim()) {
      setStepError(t('validation.phoneRequired'))
      return false
    }
    setStepError(null)
    return true
  }

  const validateStep2 = (): boolean => {
    if (ownerMode === 'existing') {
      if (!existingOwnerUserId) {
        setStepError(t('validation.ownerRequired'))
        return false
      }
      setStepError(null)
      return true
    }

    if (!ownerFullName.trim()) {
      setStepError(t('validation.ownerFullNameRequired'))
      return false
    }
    if (!ownerEmail.trim() || !ownerEmail.includes('@')) {
      setStepError(t('validation.emailInvalid'))
      return false
    }
    if (!ownerPhone.trim()) {
      setStepError(t('validation.phoneRequired'))
      return false
    }
    setStepError(null)
    return true
  }

  const handleNext = (e: React.MouseEvent<HTMLButtonElement>) => {
    e.preventDefault()
    if (step === 1 && validateStep1()) {
      setStep(2)
    } else if (step === 2 && validateStep2()) {
      setStep(3)
    }
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (step !== 3 || createMutation.isPending) return

    if (assignSubscription && !planId) {
      setStepError(t('validation.planRequired'))
      return
    }
    if (assignSubscription && !selectedPrice) {
      setStepError(t('validation.cycleNotSupported'))
      return
    }
    setStepError(null)

    try {
      await createMutation.mutateAsync({
        name: name.trim(),
        category,
        contactEmail: contactEmail.trim(),
        contactPhone: contactPhone.trim(),
        logoUrl,
        description: description.trim() || null,
        headquartersAddress: headquartersAddress.trim() || null,
        websiteUrl: websiteUrl.trim() || null,
        existingOwnerUserId:
          ownerMode === 'existing' ? existingOwnerUserId : null,
        ownerFullName: ownerMode === 'invite' ? ownerFullName.trim() : null,
        ownerEmail: ownerMode === 'invite' ? ownerEmail.trim() : null,
        ownerPhone: ownerMode === 'invite' ? ownerPhone.trim() : null,
        ownerJobTitle: ownerJobTitle.trim() || null,
        assignSubscription,
        planId: assignSubscription ? Number(planId) : null,
        planPriceId: assignSubscription ? selectedPrice?.id ?? null : null,
        isTrial: assignSubscription ? isTrial : false,
        trialDays:
          assignSubscription && isTrial ? Number(trialDays) || 14 : null,
        billingCycle: assignSubscription ? billingCycle : null,
      })
      resetAll()
      onOpenChange(false)
    } catch {
      // Handled via mutation toast
    }
  }

  const steps = [
    { num: 1 as const, label: t('wizard.steps.company'), icon: Building2Icon },
    { num: 2 as const, label: t('wizard.steps.owner'), icon: UserIcon },
    { num: 3 as const, label: t('wizard.steps.subscription'), icon: CreditCardIcon },
  ]

  return (
    <>
      <Dialog open={open} onOpenChange={handleRequestClose}>
        <DialogContent className="flex h-[min(88dvh,640px)] max-h-[88dvh] w-[min(95vw,680px)] max-w-[min(95vw,680px)] flex-col gap-0 overflow-hidden border-border p-0 sm:max-w-[min(95vw,680px)]">
          <DialogHeader className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-4 pe-12 text-start">
            <DialogTitle>{t('wizard.title')}</DialogTitle>
            <DialogDescription>{t('wizard.subtitle')}</DialogDescription>

            <div className="mt-3 grid grid-cols-3 gap-2">
              {steps.map((s) => {
                const Icon = s.icon
                const active = step === s.num
                const completed = step > s.num
                return (
                  <div
                    key={s.num}
                    className={`flex items-center gap-2 rounded-lg border px-3 py-2 text-xs font-medium ${
                      active
                        ? 'border-primary bg-primary/10 text-primary'
                        : completed
                          ? 'border-emerald-500/40 bg-emerald-500/10 text-foreground'
                          : 'border-border bg-card text-muted-foreground'
                    }`}
                  >
                    <span className="flex size-5 shrink-0 items-center justify-center rounded-full border border-current text-[11px]">
                      {completed ? <CheckIcon className="size-3" /> : s.num}
                    </span>
                    <Icon className="hidden size-3.5 shrink-0 sm:block" />
                    <span className="truncate">{s.label}</span>
                  </div>
                )
              })}
            </div>
          </DialogHeader>

          <form onSubmit={(e) => void handleSubmit(e)} className="flex min-h-0 flex-1 flex-col">
            <div className="min-h-0 flex-1 space-y-4 overflow-y-auto px-6 py-5">
              {stepError && (
                <div className="rounded-lg border border-destructive/40 bg-destructive/10 px-3 py-2 text-xs font-medium text-destructive">
                  {stepError}
                </div>
              )}

              {step === 1 && (
                <div className="space-y-4">
                  <TenantLogoField
                    companyName={name}
                    logoUrl={logoUrl}
                    onChange={setLogoUrl}
                  />

                  <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                    <div className="space-y-1.5">
                      <Label htmlFor="wizard-name">{t('wizard.fields.name')}</Label>
                      <Input
                        id="wizard-name"
                        value={name}
                        onChange={(e) => setName(e.target.value)}
                        placeholder={t('wizard.placeholders.name')}
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label>{t('wizard.fields.category')}</Label>
                      <Select
                        value={category}
                        onValueChange={(v) => setCategory((v ?? 'Other'))}
                      >
                        <SelectTrigger>
                          <SelectValue>{t(`categories.${category}`)}</SelectValue>
                        </SelectTrigger>
                        <SelectContent>
                          {CATEGORIES.map((cat) => (
                            <SelectItem key={cat} value={cat}>
                              {t(`categories.${cat}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </div>

                    <div className="space-y-1.5">
                      <Label htmlFor="wizard-email">{t('wizard.fields.contactEmail')}</Label>
                      <Input
                        id="wizard-email"
                        type="email"
                        value={contactEmail}
                        onChange={(e) => setContactEmail(e.target.value)}
                        placeholder={t('wizard.placeholders.contactEmail')}
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label htmlFor="wizard-phone">{t('wizard.fields.contactPhone')}</Label>
                      <Input
                        id="wizard-phone"
                        value={contactPhone}
                        onChange={(e) => setContactPhone(e.target.value)}
                        placeholder={t('wizard.placeholders.contactPhone')}
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label htmlFor="wizard-address">{t('wizard.fields.headquartersAddress')}</Label>
                      <Input
                        id="wizard-address"
                        value={headquartersAddress}
                        onChange={(e) => setHeadquartersAddress(e.target.value)}
                        placeholder={t('wizard.placeholders.headquartersAddress')}
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label htmlFor="wizard-website">{t('wizard.fields.websiteUrl')}</Label>
                      <Input
                        id="wizard-website"
                        value={websiteUrl}
                        onChange={(e) => setWebsiteUrl(e.target.value)}
                        placeholder={t('wizard.placeholders.websiteUrl')}
                      />
                    </div>
                  </div>

                  <div className="space-y-1.5">
                    <Label htmlFor="wizard-description">{t('wizard.fields.description')}</Label>
                    <Textarea
                      id="wizard-description"
                      rows={3}
                      value={description}
                      onChange={(e) => setDescription(e.target.value)}
                      placeholder={t('wizard.placeholders.description')}
                    />
                  </div>

                  <div className="flex items-start gap-2 rounded-lg border border-border bg-surface-subtle/40 px-3 py-2 text-xs text-muted-foreground">
                    <InfoIcon className="mt-0.5 size-4 shrink-0 text-primary" />
                    <span>{t('wizard.notes.defaultsNotice')}</span>
                  </div>
                </div>
              )}

              {step === 2 && (
                <div className="space-y-4">
                  <div className="space-y-2">
                    <Label>{t('wizard.fields.ownerMode')}</Label>
                    <SegmentedControl
                      ariaLabel={t('wizard.fields.ownerMode')}
                      value={ownerMode}
                      onValueChange={(v) => {
                        setOwnerMode(v)
                        setStepError(null)
                      }}
                      options={[
                        { value: 'invite', label: t('wizard.fields.ownerModeInvite') },
                        { value: 'existing', label: t('wizard.fields.ownerModeExisting') },
                      ]}
                    />
                  </div>

                  {ownerMode === 'existing' ? (
                    <div className="space-y-3">
                      <div className="space-y-1.5">
                        <Label htmlFor="wizard-user-search">
                          {t('wizard.fields.selectExistingUser')}
                        </Label>
                        <ExistingUserCombobox
                          id="wizard-user-search"
                          value={existingOwnerUserId}
                          onValueChange={(userId) => {
                            setExistingOwnerUserId(userId)
                            setStepError(null)
                          }}
                          enabled={open}
                        />
                      </div>

                      <div className="space-y-1.5">
                        <Label htmlFor="wizard-existing-jobtitle">
                          {t('wizard.fields.ownerJobTitle')}
                        </Label>
                        <Input
                          id="wizard-existing-jobtitle"
                          value={ownerJobTitle}
                          onChange={(e) => setOwnerJobTitle(e.target.value)}
                          placeholder={t('wizard.placeholders.ownerJobTitle')}
                        />
                      </div>
                    </div>
                  ) : (
                    <div className="space-y-4">
                      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                        <div className="space-y-1.5">
                          <Label htmlFor="wizard-owner-name">
                            {t('wizard.fields.ownerFullName')}
                          </Label>
                          <Input
                            id="wizard-owner-name"
                            value={ownerFullName}
                            onChange={(e) => setOwnerFullName(e.target.value)}
                            placeholder={t('wizard.placeholders.ownerFullName')}
                          />
                        </div>

                        <div className="space-y-1.5">
                          <Label htmlFor="wizard-owner-email">
                            {t('wizard.fields.ownerEmail')}
                          </Label>
                          <Input
                            id="wizard-owner-email"
                            type="email"
                            value={ownerEmail}
                            onChange={(e) => setOwnerEmail(e.target.value)}
                            placeholder={t('wizard.placeholders.ownerEmail')}
                          />
                        </div>

                        <div className="space-y-1.5">
                          <Label htmlFor="wizard-owner-phone">
                            {t('wizard.fields.ownerPhone')}
                          </Label>
                          <Input
                            id="wizard-owner-phone"
                            value={ownerPhone}
                            onChange={(e) => setOwnerPhone(e.target.value)}
                            placeholder={t('wizard.placeholders.ownerPhone')}
                          />
                        </div>

                        <div className="space-y-1.5">
                          <Label htmlFor="wizard-owner-jobtitle">
                            {t('wizard.fields.ownerJobTitle')}
                          </Label>
                          <Input
                            id="wizard-owner-jobtitle"
                            value={ownerJobTitle}
                            onChange={(e) => setOwnerJobTitle(e.target.value)}
                            placeholder={t('wizard.placeholders.ownerJobTitle')}
                          />
                        </div>
                      </div>

                      <div className="flex items-start gap-2 rounded-lg border border-warning/40 bg-warning/10 px-3 py-2 text-xs text-foreground">
                        <InfoIcon className="mt-0.5 size-4 shrink-0 text-warning-foreground" />
                        <span>{t('wizard.notes.pendingInvite')}</span>
                      </div>
                    </div>
                  )}
                </div>
              )}

              {step === 3 && (
                <div className="space-y-4">
                  {canAssignSubscription && (
                    <SegmentedControl
                      ariaLabel={t('wizard.fields.subscriptionMode')}
                      value={assignSubscription ? 'now' : 'later'}
                      onValueChange={(v) => setAssignSubscription(v === 'now')}
                      options={[
                        { value: 'now', label: t('wizard.fields.assignNow') },
                        { value: 'later', label: t('wizard.fields.assignLater') },
                      ]}
                    />
                  )}

                  {assignSubscription ? (
                    <div className="space-y-4">
                      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                        <div className="space-y-1.5">
                          <Label>{t('wizard.fields.selectPlan')}</Label>
                          <Select
                            value={planId}
                            onValueChange={(v) => {
                              const nextPlanId = v ?? ''
                              setPlanId(nextPlanId)
                              setStepError(null)
                              const nextPlan = activePlans.find(
                                (p) => String(p.id) === nextPlanId,
                              )
                              const activeCycles = (nextPlan?.prices ?? [])
                                .filter((pr) => pr.isActive)
                                .map((pr) => normalizeBillingCycle(pr.billingCycle))
                                .filter((c): c is BillingCycle => c !== null)
                              if (
                                activeCycles.length > 0 &&
                                !activeCycles.includes(billingCycle)
                              ) {
                                setBillingCycle(activeCycles[0])
                              }
                            }}
                          >
                            <SelectTrigger>
                              <SelectValue placeholder={t('wizard.fields.selectPlan')}>
                                {selectedPlan
                                  ? selectedPlan.name
                                  : t('wizard.fields.selectPlan')}
                              </SelectValue>
                            </SelectTrigger>
                            <SelectContent>
                              {activePlans.map((p) => (
                                <SelectItem key={p.id} value={String(p.id)}>
                                  {p.name}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
                        </div>

                        <div className="space-y-1.5">
                          <Label>{t('wizard.fields.selectCycle')}</Label>
                          <Select
                            value={billingCycle}
                            onValueChange={(v) => {
                              setBillingCycle((v ?? 'Monthly'))
                              setStepError(null)
                            }}
                          >
                            <SelectTrigger>
                              <SelectValue>{t(`cycles.${billingCycle}`)}</SelectValue>
                            </SelectTrigger>
                            <SelectContent>
                              <SelectItem value="Monthly" disabled={!monthlySupported}>
                                {t('cycles.Monthly')}
                                {!monthlySupported
                                  ? ` (${t('wizard.fields.cycleUnavailable')})`
                                  : ''}
                              </SelectItem>
                              <SelectItem value="Yearly" disabled={!yearlySupported}>
                                {t('cycles.Yearly')}
                                {!yearlySupported
                                  ? ` (${t('wizard.fields.cycleUnavailable')})`
                                  : ''}
                              </SelectItem>
                            </SelectContent>
                          </Select>
                        </div>
                      </div>

                      {selectedPrice && (
                        <div className="rounded-lg border border-border bg-surface-subtle/40 px-3.5 py-2.5 text-sm">
                          <span className="text-muted-foreground">
                            {t('wizard.fields.agreedPrice')}:{' '}
                          </span>
                          <span className="font-semibold text-foreground tabular-nums">
                            {selectedPrice.amount} {selectedPrice.currency}
                          </span>
                        </div>
                      )}

                      <div className="flex items-center gap-2.5">
                        <Checkbox
                          id="wizard-trial"
                          checked={isTrial}
                          onCheckedChange={(checked) => setIsTrial(Boolean(checked))}
                        />
                        <Label htmlFor="wizard-trial" className="cursor-pointer">
                          {t('wizard.fields.startAsTrial')}
                        </Label>
                      </div>

                      {isTrial && (
                        <div className="max-w-xs space-y-1.5">
                          <Label htmlFor="wizard-trial-days">
                            {t('wizard.fields.trialDays')}
                          </Label>
                          <Input
                            id="wizard-trial-days"
                            type="number"
                            min={1}
                            max={365}
                            value={trialDays}
                            onChange={(e) => setTrialDays(e.target.value)}
                          />
                        </div>
                      )}
                    </div>
                  ) : (
                    <div className="flex items-start gap-2 rounded-lg border border-warning/40 bg-warning/10 px-3 py-2.5 text-xs text-foreground">
                      <InfoIcon className="mt-0.5 size-4 shrink-0 text-warning-foreground" />
                      <span>{t('wizard.notes.noSubPending')}</span>
                    </div>
                  )}
                </div>
              )}
            </div>

            <DialogFooter className="shrink-0 border-t border-border bg-surface-subtle/30 px-6 py-3.5">
              <Button
                type="button"
                variant="outline"
                disabled={createMutation.isPending}
                onClick={() =>
                  step > 1
                    ? setStep((s) => (s === 3 ? 2 : 1))
                    : handleRequestClose(false)
                }
              >
                {step > 1 ? t('actions.previous') : t('actions.cancel')}
              </Button>

              {step < 3 ? (
                <Button key="wizard-next" type="button" onClick={handleNext}>
                  {t('actions.next')}
                </Button>
              ) : (
                <Button
                  key="wizard-submit"
                  type="submit"
                  disabled={createMutation.isPending}
                >
                  {createMutation.isPending && (
                    <Spinner className="me-1.5 size-4" />
                  )}
                  {t('actions.createCompany')}
                </Button>
              )}
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <AlertDialog open={confirmDiscardOpen} onOpenChange={setConfirmDiscardOpen}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t('validation.unsavedTitle')}</AlertDialogTitle>
            <AlertDialogDescription>
              {t('validation.unsavedDescription')}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t('validation.keepEditing')}</AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              onClick={() => {
                setConfirmDiscardOpen(false)
                resetAll()
                onOpenChange(false)
              }}
            >
              {t('validation.discard')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  )
}
