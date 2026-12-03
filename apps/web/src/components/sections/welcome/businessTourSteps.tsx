import { welcomeCopy } from '@/data/es-AR/welcome'

import {
  BusinessJoinIllustration,
  BusinessPublishIllustration,
  BusinessResultsIllustration,
  BusinessScanIllustration,
} from './BusinessTourIllustrations'
import type { TourStep } from './WelcomeTour'

const copy = welcomeCopy.tour.business

// "Cómo funciona" from the side of a business: join, publish the one promotion, scan, results.
export const businessTourSteps: readonly TourStep[] = [
  {
    id: 'comercio',
    title: copy.join.title,
    description: copy.join.description,
    illustration: () => <BusinessJoinIllustration />,
  },
  {
    id: 'promocion',
    title: copy.publish.title,
    description: copy.publish.description,
    illustration: () => <BusinessPublishIllustration />,
  },
  {
    id: 'mostrador',
    title: copy.scan.title,
    description: copy.scan.description,
    illustration: () => <BusinessScanIllustration />,
  },
  {
    id: 'resultados',
    title: copy.results.title,
    description: copy.results.description,
    illustration: () => <BusinessResultsIllustration />,
  },
]
