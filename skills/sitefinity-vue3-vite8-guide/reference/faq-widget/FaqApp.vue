<script setup lang="ts">
defineOptions({ name: 'FaqWidget' })

import type { FaqConfig } from './types'
import {
  Accordion,
  AccordionContent,
  AccordionItem,
  AccordionTrigger,
} from '@/components/ui/accordion'

const props = defineProps<{ serverData: FaqConfig }>()
</script>

<template>
  <section class="@container" data-testid="faq-section">
    <div class="mx-auto max-w-3xl py-8">
      <h2
        v-if="serverData.heading"
        class="text-2xl font-bold tracking-tight text-foreground"
        data-testid="faq-heading"
      >
        {{ serverData.heading }}
      </h2>

      <p
        v-if="serverData.description"
        class="mt-2 text-muted-foreground"
        data-testid="faq-description"
      >
        {{ serverData.description }}
      </p>

      <Accordion type="single" collapsible class="mt-6 w-full">
        <AccordionItem
          v-for="(faq, i) in serverData.faqs"
          :key="i"
          :value="`faq-${i}`"
          data-testid="faq-item"
        >
          <AccordionTrigger data-testid="faq-question">
            {{ faq.question }}
          </AccordionTrigger>
          <AccordionContent>
            <div
              class="prose max-w-none text-muted-foreground"
              v-html="faq.answer"
              data-testid="faq-answer"
            />
          </AccordionContent>
        </AccordionItem>
      </Accordion>
    </div>
  </section>
</template>
