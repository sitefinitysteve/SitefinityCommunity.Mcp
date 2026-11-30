export interface FaqItem {
  question: string
  answer: string
}

export interface FaqConfig {
  heading: string
  description: string
  faqs: FaqItem[]
}
